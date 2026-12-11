namespace BrickMind.Data.Parts;

/// <summary>Colore del catalogo Rebrickable (l'id è quello di Rebrickable, non generato dal database).</summary>
public sealed class CatalogColor
{
    public const int NameMaxLength = 100;
    public const int RgbLength = 6;

    // Richiesto da EF Core.
    private CatalogColor()
    {
    }

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Colore in esadecimale senza <c>#</c>, es. <c>C91A09</c>.</summary>
    public string? Rgb { get; private set; }

    public bool IsTransparent { get; private set; }

    /// <summary>Id dello stesso colore su BrickLink (serve per la disponibilità sul mercato); <c>null</c> se non noto.</summary>
    public int? BrickLinkId { get; private set; }

    public static CatalogColor Create(int id) => new() { Id = id };

    /// <summary>Aggiorna i dati; un <paramref name="brickLinkId"/> assente non cancella quello già noto.</summary>
    public void Update(string name, string? rgb, bool isTransparent, int? brickLinkId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = CatalogPart.Truncate(name.Trim(), NameMaxLength);
        Rgb = rgb is { Length: RgbLength } && rgb.All(char.IsAsciiHexDigit) ? rgb.ToUpperInvariant() : null;
        IsTransparent = isTransparent;
        BrickLinkId = brickLinkId ?? BrickLinkId;
    }
}
