using System.Net;
using BrickMind.ApiService.Features.Parts;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Features.Parts;

public class GetPartMarketTests : PartsTestContext
{
    private const string StockNew = "https://api.bricklink.com/api/store/v1/items/PART/3001/price?guide_type=stock&new_or_used=N&color_id=5";
    private const string StockUsed = "https://api.bricklink.com/api/store/v1/items/PART/3001/price?guide_type=stock&new_or_used=U&color_id=5";

    private MemoryCache _cache = null!;

    [SetUp]
    public void CreateCache() => _cache = new MemoryCache(new MemoryCacheOptions());

    [TearDown]
    public void DisposeCache() => _cache.Dispose();

    private async Task<Result<GetPartMarket.Response>> GetAsync(IPartMarketSource market, string partNumber = "3001", int colorId = 4)
    {
        await using var context = Database.CreateContext();
        var handler = new GetPartMarket.Handler(context, market, NullLogger<GetPartMarket.Handler>.Instance);
        return await handler.HandleAsync(new GetPartMarket.Query(partNumber, colorId), CancellationToken.None);
    }

    private BrickLinkPartMarketSource BrickLink(StubHttpMessageHandler handler, bool configured = true) =>
        new(CatalogClients.BrickLink(handler, CatalogClients.Options(brickLinkConfigured: configured)), _cache, Options);

    private static string Guide(int lots, int quantity, string avg) =>
        $$$"""{"meta":{"code":200},"data":{"new_or_used":"N","currency_code":"EUR","min_price":"0.05","max_price":"1.0","avg_price":"0.5","qty_avg_price":"{{{avg}}}","unit_quantity":{{{lots}}},"total_quantity":{{{quantity}}}}}""";

    [Test]
    public async Task Get_NotConfigured_ReturnsNoDataWithoutCallingBrickLink()
    {
        var handler = new StubHttpMessageHandler();

        var result = await GetAsync(BrickLink(handler, configured: false));

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(new GetPartMarket.Response("3001", 4, false, null, null)));
            Assert.That(handler.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task Get_Configured_ReturnsNewAndUsedStockAndCachesIt()
    {
        var handler = new StubHttpMessageHandler()
            .RespondJson(StockNew, Guide(120, 4500, "0.1834"))
            .RespondJson(StockUsed, Guide(0, 0, "0"));

        var first = await GetAsync(BrickLink(handler));
        await GetAsync(BrickLink(handler));

        Assert.Multiple(() =>
        {
            var availability = first.Value.Availability!;
            Assert.That(availability.New, Is.EqualTo(new PartStock(120, 4500, 0.183m, 0.05m)));
            Assert.That(availability.Used, Is.Null);
            Assert.That(availability.Currency, Is.EqualTo("EUR"));
            Assert.That(first.Value.Url, Is.EqualTo("https://www.bricklink.com/v2/catalog/catalogitem.page?P=3001#T=S&C=5"));
            Assert.That(handler.Requests, Has.Count.EqualTo(2), "seconda richiesta servita dalla cache");
        });
    }

    [Test]
    public async Task Get_BrickLinkDown_IsUnavailable()
    {
        var handler = new StubHttpMessageHandler()
            .RespondStatus("https://api.bricklink.com/", HttpStatusCode.ServiceUnavailable);

        var result = await GetAsync(BrickLink(handler));

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Unavailable));
    }

    [Test]
    public async Task Get_ColorNotInCatalog_IsNotFound()
    {
        var result = await GetAsync(new NoPartMarketSource(), colorId: 71);

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
    }
}
