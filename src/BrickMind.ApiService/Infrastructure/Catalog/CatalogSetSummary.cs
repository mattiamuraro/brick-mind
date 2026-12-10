using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>Dati principali di un set del catalogo, senza pezzi e immagini.</summary>
public sealed record CatalogSetSummary(
    string SetNumber,
    string Name,
    int? Year,
    int NumParts,
    string? ImageUrl,
    bool? IsAvailable)
{
    public static CatalogSetSummary From(CatalogSet set) =>
        new(set.SetNumber, set.Name, set.Year, set.NumParts, set.ImageUrl, set.IsAvailable);
}
