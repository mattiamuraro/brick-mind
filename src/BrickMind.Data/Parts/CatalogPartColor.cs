namespace BrickMind.Data.Parts;

/// <summary>
/// Pezzo in un colore specifico. Gli <see cref="ElementIds"/> sono i codici elemento LEGO (forma + colore),
/// quelli usati dal servizio ufficiale Pick a Brick.
/// </summary>
public sealed class CatalogPartColor
{
    public const int ElementIdsMaxLength = 400;
    public const char ElementIdSeparator = ',';

    // Richiesto da EF Core.
    private CatalogPartColor()
    {
    }

    public string PartNumber { get; private set; } = string.Empty;

    public int ColorId { get; private set; }

    public CatalogColor? Color { get; private set; }

    public int? YearFrom { get; private set; }

    public int? YearTo { get; private set; }

    public int SetCount { get; private set; }

    public string? ImageUrl { get; private set; }

    /// <summary>Codici elemento LEGO separati da virgola, dal più recente (vuoto se non noti).</summary>
    public string ElementIds { get; private set; } = string.Empty;

    public IReadOnlyList<string> GetElementIds() =>
        ElementIds.Split(ElementIdSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal static CatalogPartColor Create(string partNumber, CatalogPartColorData data)
    {
        var color = new CatalogPartColor { PartNumber = partNumber, ColorId = data.ColorId };
        color.Update(data);
        return color;
    }

    internal void Update(CatalogPartColorData data)
    {
        YearFrom = data.YearFrom;
        YearTo = data.YearTo;
        SetCount = Math.Max(0, data.SetCount);
        ImageUrl = CatalogPart.ValidUrl(data.ImageUrl);
        ElementIds = JoinElementIds(data.ElementIds);
    }

    /// <summary>Unisce i codici (distinti, solo cifre) senza superare la lunghezza della colonna.</summary>
    internal static string JoinElementIds(IEnumerable<string> elementIds)
    {
        var joined = new System.Text.StringBuilder();
        foreach (var id in elementIds.Select(e => e.Trim()).Where(e => e.Length > 0 && e.All(char.IsAsciiDigit)).Distinct())
        {
            var extra = joined.Length == 0 ? id.Length : id.Length + 1;
            if (joined.Length + extra > ElementIdsMaxLength)
            {
                break;
            }

            if (joined.Length > 0)
            {
                joined.Append(ElementIdSeparator);
            }

            joined.Append(id);
        }

        return joined.ToString();
    }
}
