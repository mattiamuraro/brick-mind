using BrickMind.Data.Parts;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>
/// Piccolo catalogo di pezzi in memoria (provider <c>Sample</c> del catalogo): comprende i pezzi dei set fittizi
/// di <see cref="Catalog.SampleSetCatalogSource"/>, un pezzo ritirato e uno mai uscito in un set.
/// </summary>
public sealed class SamplePartsCatalogSource(TimeProvider timeProvider) : IPartsCatalogSource
{
    public const string Signature = "sample-v1";

    public string Name => "Catalogo di esempio";

    public Task<string?> GetSignatureAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(Signature);

    public Task<PartsCatalogSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        var year = timeProvider.GetUtcNow().Year;

        ImportedColor[] colors =
        [
            new(0, "Black", "05131D", false, 11),
            new(4, "Red", "C91A09", false, 5),
            new(15, "White", "FFFFFF", false, 1),
            new(71, "Light Bluish Gray", "A0A5A9", false, 86),
            new(7, "Light Gray", "9BA19D", false, 9)
        ];

        ImportedPart[] parts =
        [
            Part("3001", "Brick 2 x 4", 11, 1958, year, 9000, [Color(4, 1958, year, 4000, "300121"), Color(15, 1958, year, 3000, "300101"), Color(0, 1958, year, 2000, "300126")]),
            Part("3020", "Plate 2 x 4", 14, 1963, year, 6000, [Color(0, 1963, year, 3500, "302026"), Color(71, 2003, year, 2500, "4211395")]),
            Part("3023", "Plate 1 x 2", 14, 1963, year, 12000, [Color(71, 2003, year, 7000, "4211398"), Color(15, 1963, year, 5000, "302301")]),
            Part("3062a", "Brick Round 1 x 1 Solid Stud", 20, 1979, 1995, 800, [Color(7, 1979, 1995, 500, "306202"), Color(4, 1980, 1994, 300, "306221")]),
            Part("99999pr0001", "Sample Prototype Tile", 19, null, null, 0, [Color(15, null, null, 0)])
        ];

        return Task.FromResult(new PartsCatalogSnapshot(
            [new ImportedCategory(11, "Bricks"), new ImportedCategory(14, "Plates"), new ImportedCategory(19, "Tiles"), new ImportedCategory(20, "Bricks Round and Cones")],
            colors,
            parts));
    }

    private static ImportedPart Part(
        string number,
        string name,
        int category,
        int? yearFrom,
        int? yearTo,
        int setCount,
        CatalogPartColorData[] colors) =>
        new(number, name, category, "Plastic", yearFrom, yearTo, setCount, null, colors);

    private static CatalogPartColorData Color(int colorId, int? yearFrom, int? yearTo, int setCount, params string[] elementIds) =>
        new(colorId, yearFrom, yearTo, setCount, null, elementIds);
}
