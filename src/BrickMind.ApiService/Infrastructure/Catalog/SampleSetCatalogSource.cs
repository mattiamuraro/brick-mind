namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Catalogo fittizio in memoria (provider <c>Sample</c>): consente di usare l'app e di eseguire
/// i test di integrazione senza chiavi API e senza dipendere da servizi esterni.
/// </summary>
public sealed class SampleSetCatalogSource : ISetCatalogSource, ISetCatalogSearch
{
    private static readonly IReadOnlyDictionary<string, ExternalSetData> Sets = new[]
    {
        Sample("10001-1", "Sample Space Shuttle", 2024, 1250, isAvailable: true),
        Sample("10002-1", "Sample Medieval Castle", 2019, 2300, isAvailable: false),
        Sample("10003-1", "Sample Race Car", 2025, 320, isAvailable: true),
        Sample("10004-1", "Sample Lighthouse", 2015, 870, isAvailable: null)
    }.ToDictionary(s => s.SetNumber, StringComparer.OrdinalIgnoreCase);

    public Task<ExternalSetData?> FindAsync(string setNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Sets.GetValueOrDefault(setNumber));

    public Task<IReadOnlyList<CatalogSearchResult>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IReadOnlyList<CatalogSearchResult> results = Sets.Values
            .Where(s => words.Length > 0 && words.All(w => s.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(s => s.NumParts)
            .Take(limit)
            .Select(s => new CatalogSearchResult(s.SetNumber, s.Name, s.Year, s.NumParts, s.ImageUrl))
            .ToList();
        return Task.FromResult(results);
    }

    private static ExternalSetData Sample(string setNumber, string name, int year, int numParts, bool? isAvailable) =>
        new(
            setNumber,
            name,
            year,
            numParts,
            ImageUrl: null,
            isAvailable,
            ImageUrls: [],
            Parts:
            [
                new ExternalSetPart("3001", "Brick 2 x 4", "Red", "C91A09", numParts / 2, false, null),
                new ExternalSetPart("3020", "Plate 2 x 4", "Black", "05131D", numParts - numParts / 2, false, null),
                new ExternalSetPart("3023", "Plate 1 x 2", "Light Bluish Gray", "A0A5A9", 2, true, null)
            ]);
}
