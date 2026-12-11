using System.Text.RegularExpressions;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.Data.Parts;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>
/// Stato di produzione esposto dall'API (anche come filtro dell'elenco). Un pezzo (o un colore) è in produzione
/// se compare in set usciti negli ultimi <see cref="PartsCatalogOptions.InProductionYears"/> anni, ritirato se
/// compare solo in set più vecchi, non noto se non compare in nessun set.
/// </summary>
public static class PartStatuses
{
    public const string InProduction = "inProduction";
    public const string Retired = "retired";
    public const string Unknown = "unknown";

    public static readonly IReadOnlySet<string> All = new HashSet<string>([InProduction, Retired, Unknown]);

    /// <summary>Anno minimo dell'ultimo set perché un pezzo sia considerato in produzione.</summary>
    public static int MinProductionYear(DateTimeOffset now, PartsCatalogOptions options) =>
        now.Year - Math.Max(1, options.InProductionYears) + 1;

    public static string Of(int? yearTo, int minProductionYear) =>
        yearTo is null ? Unknown : yearTo >= minProductionYear ? InProduction : Retired;
}

/// <summary>Probabilità di trovare il pezzo, in quel colore, sugli store ufficiali LEGO (Pick a Brick).</summary>
public static class OfficialStoreAvailability
{
    /// <summary>In produzione e con un codice elemento: di norma ordinabile su Pick a Brick o Bricks &amp; Pieces.</summary>
    public const string Likely = "likely";

    /// <summary>Fuori produzione: gli store ufficiali non lo vendono più.</summary>
    public const string Unlikely = "unlikely";

    /// <summary>Mai visto in un set o senza codice elemento: non è possibile dirlo.</summary>
    public const string Unknown = "unknown";

    public static string Of(string status, IReadOnlyList<string> elementIds) => status switch
    {
        PartStatuses.InProduction when elementIds.Count > 0 => Likely,
        PartStatuses.Retired => Unlikely,
        _ => Unknown
    };
}

/// <summary>Collegamenti alle pagine del pezzo sui siti esterni.</summary>
public static class PartLinks
{
    public static string Rebrickable(string partNumber) =>
        $"https://rebrickable.com/parts/{Uri.EscapeDataString(partNumber)}/";

    public static string BrickLink(string brickLinkNumber, int? brickLinkColorId = null) =>
        $"https://www.bricklink.com/v2/catalog/catalogitem.page?P={Uri.EscapeDataString(brickLinkNumber)}" +
        (brickLinkColorId is { } color ? $"#T=S&C={color}" : string.Empty);

    /// <summary>Ricerca per codice elemento sullo store ufficiale LEGO (Pick a Brick, Italia).</summary>
    public static string PickABrick(string elementId) =>
        $"https://www.lego.com/it-it/pick-and-build/pick-a-brick?query={Uri.EscapeDataString(elementId)}";
}

public static partial class PartNumbers
{
    /// <summary>Codici Rebrickable: lettere, cifre, punto, trattino e trattino basso (es. <c>3001</c>, <c>973pr1234c01</c>).</summary>
    public static bool IsValid(string? partNumber) =>
        partNumber is { Length: > 0 and <= CatalogPart.PartNumberMaxLength } && Pattern().IsMatch(partNumber);

    [GeneratedRegex(@"^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
