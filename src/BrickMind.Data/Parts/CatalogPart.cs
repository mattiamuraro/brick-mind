namespace BrickMind.Data.Parts;

/// <summary>
/// Pezzo del catalogo (una forma, in tutti i colori), importato periodicamente dalle esportazioni pubbliche
/// di Rebrickable: comprende sia i pezzi in produzione sia quelli ritirati. È condiviso tra tutti gli utenti.
/// <para>
/// I dati del catalogo (<see cref="UpdateFromCatalog"/>) e i dati fisici (<see cref="UpdatePhysicalData"/>,
/// letti su richiesta da BrickLink) hanno cicli di aggiornamento separati: l'importazione non tocca i secondi.
/// </para>
/// </summary>
public sealed class CatalogPart
{
    public const int PartNumberMaxLength = 50;
    public const int NameMaxLength = 256;
    public const int MaterialMaxLength = 50;
    public const int UrlMaxLength = 500;

    private readonly List<CatalogPartColor> _colors = [];

    // Richiesto da EF Core.
    private CatalogPart()
    {
    }

    /// <summary>Codice del pezzo nel catalogo Rebrickable, es. <c>3001</c>.</summary>
    public string PartNumber { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public int? CategoryId { get; private set; }

    public CatalogPartCategory? Category { get; private set; }

    /// <summary>Materiale, es. <c>Plastic</c>, <c>Rubber</c>, <c>Cardboard/Paper</c>.</summary>
    public string? Material { get; private set; }

    /// <summary>Primo anno in cui il pezzo compare in un set; <c>null</c> se non compare in nessun set.</summary>
    public int? YearFrom { get; private set; }

    /// <summary>Ultimo anno in cui il pezzo compare in un set.</summary>
    public int? YearTo { get; private set; }

    /// <summary>Set (distinti) che contengono il pezzo, in qualsiasi colore.</summary>
    public int SetCount { get; private set; }

    public string? ImageUrl { get; private set; }

    /// <summary>Codice del pezzo su BrickLink, se diverso o verificato (letto insieme ai dati fisici).</summary>
    public string? BrickLinkNumber { get; private set; }

    /// <summary>Peso in grammi secondo il catalogo BrickLink.</summary>
    public decimal? WeightGrams { get; private set; }

    /// <summary>Ingombro in stud (lato lungo), secondo il catalogo BrickLink.</summary>
    public decimal? LengthStuds { get; private set; }

    /// <summary>Ingombro in stud (lato corto), secondo il catalogo BrickLink.</summary>
    public decimal? WidthStuds { get; private set; }

    /// <summary>Altezza in mattoncini (1 = 9,6 mm, 1/3 = una piastra), secondo il catalogo BrickLink.</summary>
    public decimal? HeightBricks { get; private set; }

    /// <summary>Ultima lettura dei dati fisici; <c>null</c> se mai letti.</summary>
    public DateTime? PhysicalDataSyncedUtc { get; private set; }

    public IReadOnlyList<CatalogPartColor> Colors => _colors;

    public static CatalogPart Create(string partNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partNumber);
        return new CatalogPart { PartNumber = partNumber.Trim() };
    }

    /// <summary>Aggiorna i dati del catalogo; i colori sono aggiunti o aggiornati, mai rimossi.</summary>
    public void UpdateFromCatalog(
        string name,
        int? categoryId,
        string? material,
        int? yearFrom,
        int? yearTo,
        int setCount,
        string? imageUrl,
        IEnumerable<CatalogPartColorData> colors)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Name = Truncate(name.Trim(), NameMaxLength);
        CategoryId = categoryId;
        Material = string.IsNullOrWhiteSpace(material) ? null : Truncate(material.Trim(), MaterialMaxLength);
        YearFrom = yearFrom;
        YearTo = yearTo;
        SetCount = Math.Max(0, setCount);
        ImageUrl = ValidUrl(imageUrl);

        foreach (var data in colors)
        {
            var color = _colors.Find(c => c.ColorId == data.ColorId);
            if (color is null)
            {
                _colors.Add(CatalogPartColor.Create(PartNumber, data));
            }
            else
            {
                color.Update(data);
            }
        }
    }

    /// <summary>Dati fisici letti dal catalogo BrickLink (<c>null</c> dove non indicati).</summary>
    public void UpdatePhysicalData(
        string? brickLinkNumber,
        decimal? weightGrams,
        decimal? lengthStuds,
        decimal? widthStuds,
        decimal? heightBricks,
        DateTime syncedAtUtc)
    {
        BrickLinkNumber = string.IsNullOrWhiteSpace(brickLinkNumber)
            ? null
            : Truncate(brickLinkNumber.Trim(), PartNumberMaxLength);
        WeightGrams = Positive(weightGrams);
        LengthStuds = Positive(lengthStuds);
        WidthStuds = Positive(widthStuds);
        HeightBricks = Positive(heightBricks);
        PhysicalDataSyncedUtc = syncedAtUtc;
    }

    internal static string? ValidUrl(string? url) =>
        url is { Length: > 0 and <= UrlMaxLength } && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? url
            : null;

    private static decimal? Positive(decimal? value) => value is > 0 ? Math.Round(value.Value, 3) : null;

    internal static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}

/// <summary>Dati di un colore del pezzo letti dal catalogo.</summary>
public sealed record CatalogPartColorData(
    int ColorId,
    int? YearFrom,
    int? YearTo,
    int SetCount,
    string? ImageUrl,
    IReadOnlyList<string> ElementIds);
