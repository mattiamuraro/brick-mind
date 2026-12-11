using BrickMind.ApiService.Infrastructure.Catalog;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>Offerte in vendita di un pezzo, in una condizione (nuovo o usato).</summary>
/// <param name="Lots">Inserzioni (lotti) attive.</param>
/// <param name="Quantity">Pezzi disponibili in tutto.</param>
/// <param name="AveragePrice">Prezzo medio per pezzo, ponderato sulle quantità.</param>
public sealed record PartStock(int Lots, int Quantity, decimal? AveragePrice, decimal? MinPrice);

/// <param name="New">Offerte di pezzi nuovi; <c>null</c> se nessuna.</param>
/// <param name="Used">Offerte di pezzi usati; <c>null</c> se nessuna.</param>
public sealed record PartMarketAvailability(PartStock? New, PartStock? Used, string Currency, string Source);

/// <summary>Disponibilità di un pezzo sui mercati non ufficiali (venditori terzi).</summary>
public interface IPartMarketSource
{
    bool IsAvailable { get; }

    /// <param name="partNumber">Codice del pezzo sul mercato (es. il codice BrickLink).</param>
    /// <param name="colorId">Id del colore sul mercato.</param>
    /// <returns><c>null</c> se il mercato non conosce il pezzo.</returns>
    Task<PartMarketAvailability?> GetAsync(string partNumber, int colorId, CancellationToken cancellationToken);
}

public sealed class NoPartMarketSource : IPartMarketSource
{
    public bool IsAvailable => false;

    public Task<PartMarketAvailability?> GetAsync(string partNumber, int colorId, CancellationToken cancellationToken) =>
        Task.FromResult<PartMarketAvailability?>(null);
}

/// <summary>
/// Offerte attive sul marketplace di BrickLink (guida prezzi "stock"), tenute in memoria per
/// <see cref="PartsCatalogOptions.MarketCacheDuration"/>.
/// </summary>
public sealed class BrickLinkPartMarketSource(
    BrickLinkClient brickLink,
    IMemoryCache cache,
    IOptions<PartsCatalogOptions> options) : IPartMarketSource
{
    public const string Currency = "EUR";
    public const string SourceName = "BrickLink (offerte attive)";

    public bool IsAvailable => brickLink.IsConfigured;

    public async Task<PartMarketAvailability?> GetAsync(string partNumber, int colorId, CancellationToken cancellationToken)
    {
        var cacheKey = $"part-market:{partNumber}:{colorId}";
        if (cache.TryGetValue(cacheKey, out PartMarketAvailability? cached))
        {
            return cached;
        }

        var newTask = brickLink.GetPartStockGuideAsync(partNumber, colorId, isNew: true, Currency, cancellationToken);
        var usedTask = brickLink.GetPartStockGuideAsync(partNumber, colorId, isNew: false, Currency, cancellationToken);
        await Task.WhenAll(newTask, usedTask);

        var newGuide = await newTask;
        var usedGuide = await usedTask;
        var availability = newGuide is null && usedGuide is null
            ? null
            : new PartMarketAvailability(ToStock(newGuide), ToStock(usedGuide), Currency, SourceName);

        cache.Set(cacheKey, availability, options.Value.MarketCacheDuration);
        return availability;
    }

    internal static PartStock? ToStock(BrickLinkPriceGuide? guide) =>
        guide is { UnitQuantity: > 0 }
            ? new PartStock(
                guide.UnitQuantity,
                guide.TotalQuantity,
                Round(guide.QtyAvgPrice ?? guide.AvgPrice),
                Round(guide.MinPrice))
            : null;

    private static decimal? Round(decimal? price) => price is > 0 ? Math.Round(price.Value, 3) : null;
}
