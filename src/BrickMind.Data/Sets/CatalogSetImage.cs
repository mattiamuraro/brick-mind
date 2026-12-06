namespace BrickMind.Data.Sets;

/// <summary>Foto del set (la prima è normalmente la copertina).</summary>
public sealed class CatalogSetImage
{
    // Richiesto da EF Core.
    private CatalogSetImage()
    {
    }

    internal CatalogSetImage(string url, int sortOrder)
    {
        Url = url;
        SortOrder = sortOrder;
    }

    public int Id { get; private set; }

    public string SetNumber { get; private set; } = string.Empty;

    public string Url { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }
}
