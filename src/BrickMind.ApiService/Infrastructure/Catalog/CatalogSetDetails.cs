using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>Dati completi di un set del catalogo, restituiti dalle API.</summary>
public sealed record CatalogSetDetails(
    string SetNumber,
    string Name,
    int? Year,
    int NumParts,
    string? ImageUrl,
    bool? IsAvailable,
    DateTime LastSyncedUtc,
    IReadOnlyList<string> Images,
    IReadOnlyList<CatalogSetDetails.Part> Parts)
{
    public sealed record Part(
        string PartNumber,
        string Name,
        string ColorName,
        string? ColorRgb,
        int Quantity,
        bool IsSpare,
        string? ImageUrl);

    public static CatalogSetDetails From(CatalogSet set) =>
        new(
            set.SetNumber,
            set.Name,
            set.Year,
            set.NumParts,
            set.ImageUrl,
            set.IsAvailable,
            set.LastSyncedUtc,
            set.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).ToList(),
            set.Parts
                .OrderBy(p => p.IsSpare)
                .ThenBy(p => p.ColorName)
                .ThenBy(p => p.Name)
                .Select(p => new Part(p.PartNumber, p.Name, p.ColorName, p.ColorRgb, p.Quantity, p.IsSpare, p.ImageUrl))
                .ToList());
}
