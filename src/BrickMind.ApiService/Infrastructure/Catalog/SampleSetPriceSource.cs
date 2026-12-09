namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Prezzi fittizi per il catalogo <c>Sample</c> (test e sviluppo offline): listino per i set in commercio,
/// prezzi dei collezionisti per quelli ritirati, nessun prezzo per quelli a disponibilità ignota.
/// </summary>
public sealed class SampleSetPriceSource : ISetPriceSource
{
    private const string Currency = "EUR";

    private static readonly IReadOnlyDictionary<string, SetMarketPrices> Prices =
        new Dictionary<string, SetMarketPrices>(StringComparer.OrdinalIgnoreCase)
        {
            ["10001-1"] = new(Retail(129.99m), Collector(135.50m, 12, 98.00m, 7)),
            ["10002-1"] = new(Retail(199.99m), Collector(349.90m, 5, 260.00m, 11)),
            ["10003-1"] = new(Retail(29.99m), null),
        };

    public Task<SetMarketPrices> GetPricesAsync(string setNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Prices.GetValueOrDefault(setNumber) ?? SetMarketPrices.None);

    private static RetailPrice Retail(decimal amount) => new(amount, Currency, "DE", "Catalogo di esempio");

    private static CollectorPrice Collector(decimal newAverage, int newSales, decimal usedAverage, int usedSales) =>
        new(newAverage, newSales, usedAverage, usedSales, Currency, "Catalogo di esempio");
}
