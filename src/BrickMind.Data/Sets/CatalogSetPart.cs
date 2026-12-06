namespace BrickMind.Data.Sets;

/// <summary>Riga dell'inventario di un set: un pezzo in un determinato colore.</summary>
public sealed class CatalogSetPart
{
    public const int PartNumberMaxLength = 50;
    public const int PartNameMaxLength = 256;
    public const int ColorNameMaxLength = 100;
    public const int ColorRgbLength = 6;

    // Richiesto da EF Core.
    private CatalogSetPart()
    {
    }

    public int Id { get; private set; }

    public string SetNumber { get; private set; } = string.Empty;

    public string PartNumber { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string ColorName { get; private set; } = string.Empty;

    /// <summary>Colore in esadecimale senza <c>#</c>, es. <c>C91A09</c>.</summary>
    public string? ColorRgb { get; private set; }

    public int Quantity { get; private set; }

    public bool IsSpare { get; private set; }

    public string? ImageUrl { get; private set; }

    public static CatalogSetPart Create(
        string partNumber,
        string name,
        string colorName,
        string? colorRgb,
        int quantity,
        bool isSpare,
        string? imageUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partNumber);

        return new CatalogSetPart
        {
            PartNumber = partNumber,
            Name = Truncate(name, PartNameMaxLength),
            ColorName = Truncate(colorName, ColorNameMaxLength),
            ColorRgb = colorRgb is { Length: ColorRgbLength } ? colorRgb.ToUpperInvariant() : null,
            Quantity = Math.Max(0, quantity),
            IsSpare = isSpare,
            ImageUrl = imageUrl is { Length: <= CatalogSet.UrlMaxLength } ? imageUrl : null
        };
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
