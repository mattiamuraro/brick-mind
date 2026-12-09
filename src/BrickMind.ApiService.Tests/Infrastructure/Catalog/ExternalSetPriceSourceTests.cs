using System.Globalization;
using System.Net;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class ExternalSetPriceSourceTests
{
    private const string BricksetSetsUrl = "https://brickset.com/api/v3.asmx/getSets";
    private const string BrickLinkNewUrl = "https://api.bricklink.com/api/store/v1/items/SET/75192-1/price?guide_type=sold&new_or_used=N";
    private const string BrickLinkUsedUrl = "https://api.bricklink.com/api/store/v1/items/SET/75192-1/price?guide_type=sold&new_or_used=U";

    private const string BricksetSet = """
        {
          "status": "success",
          "sets": [
            {
              "setID": 1,
              "name": "Millennium Falcon",
              "LEGOCom": {
                "US": { "retailPrice": 849.99 },
                "UK": { "retailPrice": 734.99 },
                "DE": { "retailPrice": 799.99 }
              }
            }
          ]
        }
        """;

    private StubHttpMessageHandler _handler = null!;
    private MemoryCache _cache = null!;

    [SetUp]
    public void SetUp()
    {
        _handler = new StubHttpMessageHandler();
        _cache = new MemoryCache(new MemoryCacheOptions());
    }

    [TearDown]
    public void TearDown()
    {
        _handler.Dispose();
        _cache.Dispose();
    }

    private ExternalSetPriceSource CreateSource(string? bricksetKey = CatalogClients.BricksetKey, bool brickLinkConfigured = true)
    {
        var options = CatalogClients.Options(bricksetKey: bricksetKey, brickLinkConfigured: brickLinkConfigured);
        return new ExternalSetPriceSource(
            CatalogClients.Brickset(_handler, options),
            CatalogClients.BrickLink(_handler, options),
            _cache,
            options,
            NullLogger<ExternalSetPriceSource>.Instance);
    }

    private static string PriceGuide(string condition, decimal average, int sales) => $$"""
        {
          "meta": { "code": 200 },
          "data": { "new_or_used": "{{condition}}", "currency_code": "EUR", "avg_price": "{{Format(average + 10)}}",
                    "qty_avg_price": "{{Format(average)}}", "unit_quantity": {{sales}}, "total_quantity": {{sales}} }
        }
        """;

    private static string Format(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private void RespondAll()
    {
        _handler
            .RespondJson(BricksetSetsUrl, BricksetSet)
            .RespondJson(BrickLinkNewUrl, PriceGuide("N", 950.123m, 12))
            .RespondJson(BrickLinkUsedUrl, PriceGuide("U", 700m, 30));
    }

    [Test]
    public async Task GetPricesAsync_CombinesRetailAndCollectorPrices()
    {
        RespondAll();

        var prices = await CreateSource().GetPricesAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(prices.Retail, Is.EqualTo(new RetailPrice(799.99m, "EUR", "DE", "LEGO.com (via Brickset)")));
            Assert.That(prices.Collector, Is.EqualTo(
                new CollectorPrice(950.12m, 12, 700m, 30, "EUR", "BrickLink (vendite ultimi 6 mesi)")));
        });
    }

    [Test]
    public async Task GetPricesAsync_IsCached()
    {
        RespondAll();
        var source = CreateSource();

        await source.GetPricesAsync("75192-1", CancellationToken.None);
        var requests = _handler.Requests.Count;
        await source.GetPricesAsync("75192-1", CancellationToken.None);

        Assert.That(_handler.Requests, Has.Count.EqualTo(requests));
    }

    [Test]
    public async Task GetPricesAsync_SourceFailure_LeavesPriceNullAndIsNotCached()
    {
        _handler
            .RespondJson(BricksetSetsUrl, BricksetSet)
            .RespondStatus("https://api.bricklink.com/", HttpStatusCode.InternalServerError);
        var source = CreateSource();

        var prices = await source.GetPricesAsync("75192-1", CancellationToken.None);
        var requests = _handler.Requests.Count;
        await source.GetPricesAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(prices.Retail, Is.Not.Null);
            Assert.That(prices.Collector, Is.Null);
            Assert.That(_handler.Requests, Has.Count.GreaterThan(requests));
        });
    }

    [Test]
    public async Task GetPricesAsync_NotConfigured_ReturnsNoPricesWithoutCalls()
    {
        var prices = await CreateSource(bricksetKey: null, brickLinkConfigured: false)
            .GetPricesAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(prices, Is.EqualTo(SetMarketPrices.None));
            Assert.That(_handler.Requests, Is.Empty);
        });
    }

    [Test]
    public void SelectRetailPrice_FallsBackToOtherRegions()
    {
        var set = new BricksetSet
        {
            LegoCom = new()
            {
                ["DE"] = new BricksetRegionInfo(),
                ["US"] = new BricksetRegionInfo { RetailPrice = 849.99m },
                ["UK"] = new BricksetRegionInfo { RetailPrice = 0 }
            }
        };

        Assert.That(ExternalSetPriceSource.SelectRetailPrice(set),
            Is.EqualTo(new RetailPrice(849.99m, "USD", "US", "LEGO.com (via Brickset)")));
    }

    [Test]
    public void SelectRetailPrice_NoPrices_ReturnsNull()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ExternalSetPriceSource.SelectRetailPrice(null), Is.Null);
            Assert.That(ExternalSetPriceSource.SelectRetailPrice(new BricksetSet()), Is.Null);
        });
    }

    [Test]
    public void ToCollectorPrice_WithoutSales_ReturnsNull()
    {
        var empty = new BrickLinkPriceGuide("N", "EUR", null, null, null, null, 0, 0);

        Assert.Multiple(() =>
        {
            Assert.That(ExternalSetPriceSource.ToCollectorPrice(null, null), Is.Null);
            Assert.That(ExternalSetPriceSource.ToCollectorPrice(empty, empty), Is.Null);
        });
    }

    [Test]
    public void ToCollectorPrice_OnlyUsedSales_KeepsNewAverageNull()
    {
        var used = new BrickLinkPriceGuide("U", "EUR", 1, 2, 120m, null, 3, 3);

        Assert.That(ExternalSetPriceSource.ToCollectorPrice(null, used),
            Is.EqualTo(new CollectorPrice(null, 0, 120m, 3, "EUR", "BrickLink (vendite ultimi 6 mesi)")));
    }
}
