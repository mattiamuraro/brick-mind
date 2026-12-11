using BrickMind.Data.Parts;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>Catalogo completo dei pezzi letto dalla sorgente, pronto da importare.</summary>
public sealed record PartsCatalogSnapshot(
    IReadOnlyList<ImportedCategory> Categories,
    IReadOnlyList<ImportedColor> Colors,
    IReadOnlyList<ImportedPart> Parts);

public sealed record ImportedCategory(int Id, string Name);

public sealed record ImportedColor(int Id, string Name, string? Rgb, bool IsTransparent, int? BrickLinkId);

/// <param name="YearFrom">Primo anno in cui il pezzo compare in un set (qualsiasi colore).</param>
/// <param name="YearTo">Ultimo anno in cui il pezzo compare in un set (qualsiasi colore).</param>
/// <param name="SetCount">Set distinti che lo contengono.</param>
public sealed record ImportedPart(
    string PartNumber,
    string Name,
    int? CategoryId,
    string? Material,
    int? YearFrom,
    int? YearTo,
    int SetCount,
    string? ImageUrl,
    IReadOnlyList<CatalogPartColorData> Colors);
