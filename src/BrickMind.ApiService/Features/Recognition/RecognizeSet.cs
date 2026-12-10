using System.Security.Claims;
using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Recognition;

/// <summary>
/// Riconosce un set da una foto (scatola, istruzioni o modello montato) e propone i candidati
/// verificati sul catalogo. Non salva nulla nella collezione: l'utente sceglie e conferma
/// il set nel form di registrazione, che usa <c>POST /api/sets</c>.
/// </summary>
public static class RecognizeSet
{
    public const long MaxImageBytes = 10 * 1024 * 1024;

    /// <summary>Limite del corpo della richiesta: la foto più il margine per l'involucro multipart.</summary>
    public const long MaxRequestBytes = MaxImageBytes + 64 * 1024;

    public static readonly IReadOnlySet<string> AllowedMediaTypes =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    public sealed record Command(ReadOnlyMemory<byte> Image, string MediaType);

    /// <summary>Come è stato individuato il candidato.</summary>
    public static class MatchSources
    {
        /// <summary>Numero letto/ipotizzato dal modello e confermato dal catalogo (nome coerente).</summary>
        public const string Number = "number";

        /// <summary>Trovato cercando nel catalogo il nome indicato dal modello.</summary>
        public const string Name = "name";
    }

    /// <summary>Set del catalogo proposto all'utente.</summary>
    public sealed record Candidate(
        string SetNumber,
        string Name,
        int? Year,
        int NumParts,
        string? ImageUrl,
        bool? IsAvailable,
        double Confidence,
        string MatchedBy,
        bool IsInCollection);

    /// <param name="Candidates">Set trovati nel catalogo, dal più probabile.</param>
    /// <param name="Unmatched">Numeri proposti dal modello ma assenti dal catalogo.</param>
    /// <param name="Description">Cosa il modello vede nella foto.</param>
    public sealed record Response(
        IReadOnlyList<Candidate> Candidates,
        IReadOnlyList<string> Unmatched,
        string? Description);

    public static class Errors
    {
        public static Error InvalidImage(string message) =>
            Error.Validation(new Dictionary<string, string[]> { ["image"] = [message] });
    }

    public sealed class Handler(
        ISetRecognizer recognizer,
        CatalogSetStore catalog,
        ISetCatalogSearch search,
        AppDbContext dbContext,
        IOptions<RecognitionOptions> options,
        ILogger<Handler> logger)
    {
        /// <summary>Penalità sulla confidenza quando il numero esiste ma il nome non corrisponde.</summary>
        internal const double NameMismatchPenalty = 0.4;

        /// <summary>Penalità sulla confidenza dei set trovati per nome (il nome è meno specifico del numero).</summary>
        internal const double NameSearchPenalty = 0.8;

        /// <summary>Limite alle ipotesi del modello verificate sul catalogo (ognuna costa chiamate esterne).</summary>
        internal const int MaxGuesses = 5;

        public async Task<Result<Response>> HandleAsync(Guid userId, Command command, CancellationToken cancellationToken)
        {
            var validation = Validate(command);
            if (validation is not null)
            {
                return validation;
            }

            var recognition = await recognizer.RecognizeAsync(command.Image, command.MediaType, cancellationToken);
            if (recognition.IsFailure)
            {
                return recognition.Error;
            }

            var maxCandidates = Math.Max(1, options.Value.MaxCandidates);
            var found = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
            var unmatched = new List<string>();
            var catalogUnavailable = false;

            void Add(Candidate candidate)
            {
                // Lo stesso set può arrivare sia per numero sia per nome: si tiene la confidenza più alta.
                if (!found.TryGetValue(candidate.SetNumber, out var existing) || existing.Confidence < candidate.Confidence)
                {
                    found[candidate.SetNumber] = candidate;
                }
            }

            foreach (var guess in recognition.Value.Candidates.Take(MaxGuesses))
            {
                var nameConfirmed = false;

                if (SetNumber.TryNormalize(guess.SetNumber, out var setNumber))
                {
                    var lookup = await catalog.GetOrSynchronizeAsync(setNumber, forceRefresh: false, cancellationToken);
                    if (lookup.IsSuccess)
                    {
                        var set = lookup.Value;
                        nameConfirmed = guess.Name is null || SetNames.AreSimilar(guess.Name, set.Name);
                        Add(new Candidate(
                            set.SetNumber, set.Name, set.Year, set.NumParts, set.ImageUrl, set.IsAvailable,
                            nameConfirmed ? guess.Confidence : guess.Confidence * NameMismatchPenalty,
                            MatchSources.Number,
                            IsInCollection: false));
                    }
                    else if (lookup.Error.Type == ErrorType.Unavailable)
                    {
                        catalogUnavailable = true;
                    }
                    else if (!unmatched.Contains(setNumber))
                    {
                        unmatched.Add(setNumber);
                    }
                }

                // I modelli leggono bene il nome ma spesso "ricordano" male il numero dei set montati:
                // se il numero non conferma il nome, si cerca il nome nel catalogo.
                if (!nameConfirmed && guess.Name is not null)
                {
                    var results = await SearchByNameAsync(guess.Name, maxCandidates, cancellationToken);
                    if (results is null)
                    {
                        catalogUnavailable = true;
                        continue;
                    }

                    var confidence = guess.Confidence * NameSearchPenalty;
                    foreach (var result in results)
                    {
                        Add(new Candidate(
                            result.SetNumber, result.Name, result.Year, result.NumParts, result.ImageUrl, null,
                            confidence, MatchSources.Name, IsInCollection: false));
                        confidence *= NameSearchPenalty;
                    }
                }
            }

            var candidates = found.Values
                .OrderByDescending(c => c.Confidence)
                .Take(maxCandidates)
                .ToList();

            // Se il catalogo non risponde e non c'è nessun candidato verificato, meglio dirlo
            // esplicitamente che restituire un "nessun set riconosciuto" fuorviante.
            if (candidates.Count == 0 && catalogUnavailable)
            {
                return SetErrors.CatalogUnavailable;
            }

            if (candidates.Count > 0)
            {
                var numbers = candidates.Select(c => c.SetNumber).ToList();
                var owned = await dbContext.UserSets
                    .Where(s => s.UserId == userId && numbers.Contains(s.SetNumber))
                    .Select(s => s.SetNumber)
                    .ToListAsync(cancellationToken);

                candidates = candidates
                    .Select(c => c with { IsInCollection = owned.Contains(c.SetNumber, StringComparer.OrdinalIgnoreCase) })
                    .ToList();
            }

            return new Response(candidates, unmatched, recognition.Value.Description);
        }

        private static Error? Validate(Command command)
        {
            if (command.Image.IsEmpty)
            {
                return Errors.InvalidImage("Seleziona o scatta una foto.");
            }

            if (command.Image.Length > MaxImageBytes)
            {
                return Errors.InvalidImage("La foto supera i 10 MB.");
            }

            return AllowedMediaTypes.Contains(command.MediaType)
                ? null
                : Errors.InvalidImage("Formato non supportato: usa JPEG, PNG o WebP.");
        }

        private async Task<IReadOnlyList<CatalogSearchResult>?> SearchByNameAsync(
            string name,
            int limit,
            CancellationToken cancellationToken)
        {
            try
            {
                return await search.SearchAsync(name, limit, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Ricerca per nome \"{Name}\" nel catalogo non riuscita", name);
                return null;
            }
        }
    }

    /// <summary>Confronto tollerante tra il nome indicato dal modello e quello del catalogo.</summary>
    internal static class SetNames
    {
        private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
        {
            "lego", "set", "the", "and", "with", "of", "di", "il", "la", "con"
        };

        /// <summary>Vero se i due nomi condividono almeno una parola significativa.</summary>
        public static bool AreSimilar(string a, string b) => Words(a).Overlaps(Words(b));

        private static HashSet<string> Words(string name) =>
            name
                .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length >= 3 && !Ignored.Contains(w))
                .Select(w => w.ToLowerInvariant())
                .ToHashSet();

        private static readonly char[] Separators = [' ', '-', '_', ',', '.', ':', ';', '\'', '"', '(', ')', '/', '&', '!'];
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("recognition/sets", async (
                    HttpRequest request,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    // Il form viene letto qui e non tramite binding di IFormFile: un corpo oltre il limite
                    // fa fallire la lettura con un'eccezione, che il binding trasformerebbe in un 500.
                    var image = await ReadImageAsync(request, ct);
                    if (image.IsFailure)
                    {
                        return image.ToProblemDetails();
                    }

                    var result = await handler.HandleAsync(userId, image.Value, ct);
                    return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .RequireRateLimiting(RateLimitPolicies.Recognition)
                // Upload multipart da una SPA sulla stessa origine: il cookie di autenticazione è
                // SameSite=Strict, quindi una richiesta cross-site non risulterebbe autenticata.
                .DisableAntiforgery()
                .WithFormOptions(multipartBodyLengthLimit: MaxRequestBytes)
                .WithName("RecognizeSet")
                .WithTags("Recognition")
                .Accepts<IFormFile>("multipart/form-data")
                .ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
                .Produces<Response>()
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }

        private static async Task<Result<Command>> ReadImageAsync(HttpRequest request, CancellationToken ct)
        {
            var tooLarge = Errors.InvalidImage("La foto supera i 10 MB.");

            if (request.ContentLength > MaxRequestBytes)
            {
                return tooLarge;
            }

            IFormCollection form;
            try
            {
                form = await request.ReadFormAsync(ct);
            }
            catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
            {
                // Limite del corpo multipart superato (es. upload senza Content-Length).
                return tooLarge;
            }

            var file = form.Files.GetFile("image");
            if (file is null)
            {
                return new Command(ReadOnlyMemory<byte>.Empty, string.Empty);
            }

            // Controllo anticipato sulla dimensione per non caricare in memoria file enormi.
            if (file.Length > MaxImageBytes)
            {
                return tooLarge;
            }

            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, ct);
            return new Command(buffer.ToArray(), file.ContentType ?? string.Empty);
        }
    }
}
