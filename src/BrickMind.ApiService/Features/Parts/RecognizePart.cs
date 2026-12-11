using System.Linq.Expressions;
using System.Text.RegularExpressions;
using BrickMind.ApiService.Features.Recognition;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Parts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>
/// Cerca un pezzo da una foto: il modello vision (locale) descrive il pezzo con un nome nello stile del catalogo e il
/// colore, poi i candidati si cercano nel catalogo dei pezzi importato. Non salva nulla.
/// </summary>
public static partial class RecognizePart
{
    /// <summary>Pezzi proposti al massimo.</summary>
    public const int MaxCandidates = 8;

    /// <summary>
    /// Ipotesi del riconoscitore considerate: il nome ricavato dalle osservazioni, le alternative con le stesse misure
    /// e i nomi proposti dal modello.
    /// </summary>
    internal const int MaxGuesses = 6;

    /// <summary>Pezzi del catalogo presi per ogni ipotesi.</summary>
    internal const int ResultsPerGuess = 4;

    /// <summary>
    /// Riduzione della confidenza per ogni risultato successivo della stessa ipotesi: sono varianti con parole in più
    /// (es. "Brick 1 x 2 x 2 with…"), meno probabili del nome esatto di un'ipotesi alternativa.
    /// </summary>
    internal const double NextResultPenalty = 0.5;

    /// <summary>Riduzione della confidenza se il pezzo non esiste nel colore riconosciuto.</summary>
    internal const double ColorMismatchPenalty = 0.85;

    /// <summary>Riduzione della confidenza di un codice letto sul pezzo che non corrisponde al tipo riconosciuto.</summary>
    internal const double NumberMismatchPenalty = 0.2;

    public sealed record Command(ReadOnlyMemory<byte> Image, string MediaType);

    /// <summary>Come è stato individuato il candidato.</summary>
    public static class MatchSources
    {
        /// <summary>Codice letto sul pezzo e presente nel catalogo.</summary>
        public const string Number = "number";

        /// <summary>Nome del catalogo che inizia con (o contiene) il nome indicato dal modello.</summary>
        public const string Name = "name";

        /// <summary>Nome del catalogo che contiene parte delle parole indicate dal modello.</summary>
        public const string Words = "words";
    }

    /// <param name="ColorId">Colore riconosciuto, se il pezzo esiste in quel colore.</param>
    /// <param name="ImageUrl">Immagine del pezzo nel colore riconosciuto, se disponibile.</param>
    public sealed record Candidate(
        string PartNumber,
        string Name,
        string? CategoryName,
        string? ImageUrl,
        int? YearFrom,
        int? YearTo,
        string Status,
        int? ColorId,
        string? ColorName,
        long OwnedQuantity,
        double Confidence,
        string MatchedBy);

    /// <param name="SearchText">Nome più probabile, per proseguire con la ricerca testuale dell'elenco.</param>
    /// <param name="ColorName">Colore riconosciuto dal modello, con il nome del catalogo se trovato.</param>
    public sealed record Response(
        IReadOnlyList<Candidate> Candidates,
        string? SearchText,
        string? ColorName,
        string? Description);

    private sealed record Match(CatalogPart Part, double Confidence, string MatchedBy);

    public sealed class Handler(
        IPartRecognizer recognizer,
        AppDbContext dbContext,
        IOptions<PartsCatalogOptions> options,
        TimeProvider timeProvider)
    {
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

            var guesses = recognition.Value.Candidates.Take(MaxGuesses).ToList();
            var found = new Dictionary<string, Match>(StringComparer.OrdinalIgnoreCase);

            void Add(CatalogPart part, double confidence, string matchedBy)
            {
                if (!found.TryGetValue(part.PartNumber, out var existing) || existing.Confidence < confidence)
                {
                    found[part.PartNumber] = new Match(part, confidence, matchedBy);
                }
            }

            foreach (var guess in guesses)
            {
                if (guess.PartNumber is { } number && PartNumbers.IsValid(number)
                    && await dbContext.CatalogParts.AsNoTracking().FirstOrDefaultAsync(p => p.PartNumber == number, cancellationToken)
                        is { } byNumber)
                {
                    // I modelli piccoli a volte "leggono" codici inesistenti: il codice vale solo se il pezzo è del tipo
                    // riconosciuto (es. un "Brick 1 x 1" non può essere un elmetto per minifig).
                    var consistent = SameType(guess.Name, byNumber.Name);
                    Add(byNumber, consistent ? guess.Confidence : guess.Confidence * NumberMismatchPenalty, MatchSources.Number);
                }

                var (parts, matchedBy, penalty) = await SearchByNameAsync(guess.Name, cancellationToken);
                var confidence = guess.Confidence * penalty;
                foreach (var part in parts)
                {
                    Add(part, confidence, matchedBy);
                    confidence *= NextResultPenalty;
                }
            }

            var color = await FindColorAsync(recognition.Value.ColorName, cancellationToken);
            var candidates = await ToCandidatesAsync(userId, found.Values.ToList(), color, cancellationToken);

            return new Response(
                candidates,
                guesses.Select(g => NormalizeName(g.Name)).FirstOrDefault(n => n.Length > 0),
                color?.Name ?? recognition.Value.ColorName,
                recognition.Value.Description);
        }

        /// <summary>
        /// Cerca il nome nel catalogo, dal confronto più preciso al più largo, sempre a parole intere ("1 x 1" non
        /// trova "1 x 10"): nome uguale o che inizia con il testo, nome che lo contiene, nome che contiene tutte le
        /// parole (togliendo le ultime finché c'è un risultato). Prima i nomi che finiscono con il testo (i più
        /// vicini), poi i pezzi più diffusi.
        /// </summary>
        internal async Task<(IReadOnlyList<CatalogPart> Parts, string MatchedBy, double Penalty)> SearchByNameAsync(
            string name, CancellationToken cancellationToken)
        {
            var text = NormalizeName(name);
            if (text.Length == 0)
            {
                return ([], MatchSources.Name, 1);
            }

            var prefix = text + " ";
            var suffix = " " + text;
            var infix = " " + text + " ";
            Expression<Func<CatalogPart, bool>> closest = p => p.Name == text || p.Name.EndsWith(suffix);

            var parts = await TopAsync(
                dbContext.CatalogParts.Where(p => p.Name == text || p.Name.StartsWith(prefix)), closest, cancellationToken);
            if (parts.Count > 0)
            {
                return (parts, MatchSources.Name, 1);
            }

            parts = await TopAsync(
                dbContext.CatalogParts.Where(p => p.Name.EndsWith(suffix) || p.Name.Contains(infix)), closest, cancellationToken);
            if (parts.Count > 0)
            {
                return (parts, MatchSources.Name, 0.9);
            }

            // "x" delle misure compare in quasi tutti i nomi: non restringe nulla.
            var words = text.Split(' ').Where(w => !w.Equals("x", StringComparison.OrdinalIgnoreCase)).ToList();
            for (var count = words.Count; count >= 1; count--)
            {
                var query = dbContext.CatalogParts.AsQueryable();
                foreach (var word in words.Take(count))
                {
                    query = query.Where(HasWord(word));
                }

                parts = await TopAsync(query, closest, cancellationToken);
                if (parts.Count > 0)
                {
                    return (parts, MatchSources.Words, 0.7 * Math.Pow(0.7, words.Count - count));
                }
            }

            return ([], MatchSources.Words, 1);
        }

        /// <summary>Nome che contiene la parola intera.</summary>
        private static Expression<Func<CatalogPart, bool>> HasWord(string word)
        {
            var prefix = word + " ";
            var suffix = " " + word;
            var infix = " " + word + " ";
            return p => p.Name == word || p.Name.StartsWith(prefix) || p.Name.EndsWith(suffix) || p.Name.Contains(infix);
        }

        private static Task<List<CatalogPart>> TopAsync(
            IQueryable<CatalogPart> query, Expression<Func<CatalogPart, bool>> closest, CancellationToken cancellationToken) =>
            query
                .AsNoTracking()
                .Include(p => p.Category)
                .OrderByDescending(closest)
                .ThenByDescending(p => p.SetCount)
                .ThenBy(p => p.Name.Length)
                .ThenBy(p => p.PartNumber)
                .Take(ResultsPerGuess)
                .ToListAsync(cancellationToken);

        /// <summary>Colore del catalogo con il nome indicato dal modello (uguale, o che lo contiene).</summary>
        private async Task<CatalogColor?> FindColorAsync(string? name, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var colors = await dbContext.CatalogColors.AsNoTracking().ToListAsync(cancellationToken);
            var wanted = name.Trim().Replace("Grey", "Gray", StringComparison.OrdinalIgnoreCase);
            return colors.FirstOrDefault(c => c.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                   ?? colors.Where(c => c.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                       .OrderBy(c => c.Name.Length)
                       .FirstOrDefault();
        }

        private async Task<IReadOnlyList<Candidate>> ToCandidatesAsync(
            Guid userId, IReadOnlyList<Match> matches, CatalogColor? color, CancellationToken cancellationToken)
        {
            if (matches.Count == 0)
            {
                return [];
            }

            var partNumbers = matches.Select(m => m.Part.PartNumber).ToList();
            var inColor = color is null
                ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                : (await dbContext.CatalogPartColors
                    .AsNoTracking()
                    .Where(pc => pc.ColorId == color.Id && partNumbers.Contains(pc.PartNumber))
                    .Select(pc => new { pc.PartNumber, pc.ImageUrl })
                    .ToListAsync(cancellationToken))
                .ToDictionary(pc => pc.PartNumber, pc => pc.ImageUrl, StringComparer.OrdinalIgnoreCase);

            var owned = await PartOwnership.TotalsAsync(dbContext, userId, partNumbers, cancellationToken);
            var minYear = PartStatuses.MinProductionYear(timeProvider.GetUtcNow(), options.Value);

            return matches
                .Select(m =>
                {
                    var existsInColor = inColor.TryGetValue(m.Part.PartNumber, out var colorImage);
                    return new Candidate(
                        m.Part.PartNumber,
                        m.Part.Name,
                        m.Part.Category?.Name,
                        existsInColor ? colorImage ?? m.Part.ImageUrl : m.Part.ImageUrl,
                        m.Part.YearFrom,
                        m.Part.YearTo,
                        PartStatuses.Of(m.Part.YearTo, minYear),
                        existsInColor ? color!.Id : null,
                        existsInColor ? color!.Name : null,
                        owned.GetValueOrDefault(m.Part.PartNumber),
                        Math.Round(color is not null && !existsInColor ? m.Confidence * ColorMismatchPenalty : m.Confidence, 3),
                        m.MatchedBy);
                })
                .OrderByDescending(c => c.Confidence)
                .ThenBy(c => c.PartNumber, StringComparer.OrdinalIgnoreCase)
                .Take(MaxCandidates)
                .ToList();
        }
    }

    /// <summary>Vero se i due nomi iniziano con la stessa parola (il tipo: Brick, Plate, Tile…) o se il primo è vuoto.</summary>
    internal static bool SameType(string? recognizedName, string catalogName)
    {
        var type = NormalizeName(recognizedName).Split(' ')[0];
        return type.Length == 0 || catalogName.Split(' ')[0].Equals(type, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Nome nella forma del catalogo: misure con la "x" separata (<c>2x4</c> → <c>2 x 4</c>), spazi singoli,
    /// lunghezza limitata come la ricerca dell'elenco.
    /// </summary>
    internal static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var text = Dimensions().Replace(name, "$1 x ");
        text = Spaces().Replace(text, " ").Trim();
        return text.Length > ListParts.SearchMaxLength ? text[..ListParts.SearchMaxLength].TrimEnd() : text;
    }

    [GeneratedRegex(@"(\d)\s*[xX×]\s*(?=\d)")]
    private static partial Regex Dimensions();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("recognition/parts", async (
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
                .WithName("RecognizePart")
                .WithTags("Recognition")
                .Produces<Response>();
        }
    }
}
