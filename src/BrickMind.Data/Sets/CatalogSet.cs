namespace BrickMind.Data.Sets;

/// <summary>
/// Set del catalogo ufficiale, recuperato dai servizi esterni (Rebrickable/Brickset) e memorizzato
/// in cache. È condiviso tra tutti gli utenti: le collezioni personali lo referenziano tramite <see cref="UserSet"/>.
/// </summary>
public sealed class CatalogSet
{
    public const int SetNumberMaxLength = 20;
    public const int NameMaxLength = 256;
    public const int UrlMaxLength = 500;

    private readonly List<CatalogSetImage> _images = [];
    private readonly List<CatalogSetPart> _parts = [];

    // Richiesto da EF Core.
    private CatalogSet()
    {
    }

    /// <summary>Numero del set nel formato del catalogo, es. <c>75192-1</c>.</summary>
    public string SetNumber { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public int? Year { get; private set; }

    public int NumParts { get; private set; }

    /// <summary>Immagine principale (usata come icona/copertina).</summary>
    public string? ImageUrl { get; private set; }

    /// <summary>
    /// <c>true</c> se il set è ancora in commercio, <c>false</c> se ritirato, <c>null</c> se non noto.
    /// </summary>
    public bool? IsAvailable { get; private set; }

    public DateTime LastSyncedUtc { get; private set; }

    public IReadOnlyList<CatalogSetImage> Images => _images;

    public IReadOnlyList<CatalogSetPart> Parts => _parts;

    public static CatalogSet Create(string setNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(setNumber);
        return new CatalogSet { SetNumber = setNumber };
    }

    /// <summary>Sostituisce tutti i dati con quelli appena letti dal catalogo esterno.</summary>
    public void Synchronize(
        string name,
        int? year,
        int numParts,
        string? imageUrl,
        bool? isAvailable,
        IEnumerable<string> imageUrls,
        IEnumerable<CatalogSetPart> parts,
        DateTime syncedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = name.Trim();
        Year = year;
        NumParts = Math.Max(0, numParts);
        ImageUrl = imageUrl;
        IsAvailable = isAvailable;
        LastSyncedUtc = syncedAtUtc;

        _images.Clear();
        _images.AddRange(imageUrls
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select((url, index) => new CatalogSetImage(url, index)));

        _parts.Clear();
        _parts.AddRange(parts);
    }
}
