using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Prezzo di listino da Brickset (dati LEGO.com) e prezzo dei collezionisti da BrickLink.
/// I risultati sono tenuti in memoria per <see cref="CatalogOptions.PriceCacheDuration"/>; quelli
/// ottenuti con una fonte in errore non vengono memorizzati, così da riprovare alla richiesta successiva.
/// </summary>
public sealed class ExternalSetPriceSource(
    BricksetClient brickset,
    BrickLinkClient brickLink,
    IMemoryCache cache,
    IOptions<CatalogOptions> options,
    ILogger<ExternalSetPriceSource> logger) : ISetPriceSource
{
    /// <summary>Valuta in cui sono richiesti i prezzi dei collezionisti.</summary>
    public const string CollectorCurrency = "EUR";

    /// <summary>Regioni di LEGO.com in ordine di preferenza, con la relativa valuta: prima lo store europeo.</summary>
    public static readonly IReadOnlyList<(string Region, string Currency)> RetailRegions =
    [
        ("DE", "EUR"),
        ("UK", "GBP"),
        ("US", "USD"),
        ("CA", "CAD")
    ];

    public async Task<SetMarketPrices> GetPricesAsync(string setNumber, CancellationToken cancellationToken)
    {
        var cacheKey = $"set-prices:{setNumber}";
        if (cache.TryGetValue(cacheKey, out SetMarketPrices? cached) && cached is not null)
        {
            return cached;
        }

        var retailTask = GetRetailAsync(setNumber, cancellationToken);
        var collectorTask = GetCollectorAsync(setNumber, cancellationToken);
        await Task.WhenAll(retailTask, collectorTask);

        var (retail, retailFailed) = await retailTask;
        var (collector, collectorFailed) = await collectorTask;
        var prices = new SetMarketPrices(retail, collector);

        if (!retailFailed && !collectorFailed)
        {
            cache.Set(cacheKey, prices, options.Value.PriceCacheDuration);
        }

        return prices;
    }

    private async Task<(RetailPrice? Price, bool Failed)> GetRetailAsync(string setNumber, CancellationToken cancellationToken)
    {
        if (!brickset.IsConfigured)
        {
            return (null, false);
        }

        try
        {
            var set = await brickset.GetSetAsync(setNumber, cancellationToken);
            return (SelectRetailPrice(set), false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Brickset non disponibile: prezzo di listino del set {SetNumber} non determinato", setNumber);
            return (null, true);
        }
    }

    private async Task<(CollectorPrice? Price, bool Failed)> GetCollectorAsync(string setNumber, CancellationToken cancellationToken)
    {
        if (!brickLink.IsConfigured)
        {
            return (null, false);
        }

        try
        {
            var newTask = brickLink.GetSoldPriceGuideAsync(setNumber, isNew: true, CollectorCurrency, cancellationToken);
            var usedTask = brickLink.GetSoldPriceGuideAsync(setNumber, isNew: false, CollectorCurrency, cancellationToken);
            await Task.WhenAll(newTask, usedTask);

            return (ToCollectorPrice(await newTask, await usedTask), false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "BrickLink non disponibile: prezzo dei collezionisti del set {SetNumber} non determinato", setNumber);
            return (null, true);
        }
    }

    internal static RetailPrice? SelectRetailPrice(BricksetSet? set)
    {
        if (set?.LegoCom is null)
        {
            return null;
        }

        foreach (var (region, currency) in RetailRegions)
        {
            if (set.LegoCom.TryGetValue(region, out var info) && info.RetailPrice is > 0 and var amount)
            {
                return new RetailPrice(amount, currency, region, "LEGO.com (via Brickset)");
            }
        }

        return null;
    }

    internal static CollectorPrice? ToCollectorPrice(BrickLinkPriceGuide? newGuide, BrickLinkPriceGuide? usedGuide)
    {
        var newAverage = Average(newGuide);
        var usedAverage = Average(usedGuide);

        return newAverage is null && usedAverage is null
            ? null
            : new CollectorPrice(
                newAverage,
                newAverage is null ? 0 : newGuide!.UnitQuantity,
                usedAverage,
                usedAverage is null ? 0 : usedGuide!.UnitQuantity,
                CollectorCurrency,
                "BrickLink (vendite ultimi 6 mesi)");
    }

    /// <summary>Media ponderata sulle quantità; <c>null</c> se non ci sono vendite.</summary>
    private static decimal? Average(BrickLinkPriceGuide? guide) =>
        guide is { UnitQuantity: > 0 } && (guide.QtyAvgPrice ?? guide.AvgPrice) is > 0 and var price
            ? Math.Round(price, 2)
            : null;
}
