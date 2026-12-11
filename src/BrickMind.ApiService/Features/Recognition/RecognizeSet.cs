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
    public const long MaxImageBytes = RecognitionImage.MaxImageBytes;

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
            var validation = RecognitionImage.Validate(command.Image, command.MediaType);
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
                    var lookup = await catalog.GetSummaryOrSynchronizeAsync(setNumber, cancellationToken);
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
                    CurrentUser user,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    var image = await RecognitionImage.ReadAsync(request, ct);
                    if (image.IsFailure)
                    {
                        return image.ToProblemDetails();
                    }

                    var result = await handler.HandleAsync(user.Id, new Command(image.Value.Image, image.Value.MediaType), ct);
                    return result.ToHttpResult(value => Results.Ok(value));
                })
                .AcceptsRecognitionImage()
                .WithName("RecognizeSet")
                .WithTags("Recognition")
                .Produces<Response>();
        }
    }
}
