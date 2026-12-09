using System.Net;
using System.Web;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.Time.Testing;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class BrickLinkClientTests
{
    private const string PriceUrl = "https://api.bricklink.com/api/store/v1/items/SET/75192-1/price";

    private StubHttpMessageHandler _handler = null!;

    [SetUp]
    public void SetUp() => _handler = new StubHttpMessageHandler();

    [TearDown]
    public void TearDown() => _handler.Dispose();

    [TestCase(true, true)]
    [TestCase(false, false)]
    public void IsConfigured_DependsOnCredentials(bool configured, bool expected)
    {
        var client = CatalogClients.BrickLink(_handler, CatalogClients.Options(brickLinkConfigured: configured));

        Assert.That(client.IsConfigured, Is.EqualTo(expected));
    }

    [Test]
    public async Task GetSoldPriceGuideAsync_SendsSignedRequestWithQuery()
    {
        _handler.RespondJson(PriceUrl, """{ "meta": { "code": 200 }, "data": { "unit_quantity": 0, "total_quantity": 0 } }""");
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));

        await CatalogClients.BrickLink(_handler, timeProvider: time)
            .GetSoldPriceGuideAsync("75192-1", isNew: false, "EUR", CancellationToken.None);

        var request = _handler.Requests.Single();
        var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
        var authorization = request.Headers.GetValues("Authorization").Single();
        Assert.Multiple(() =>
        {
            Assert.That(query["guide_type"], Is.EqualTo("sold"));
            Assert.That(query["new_or_used"], Is.EqualTo("U"));
            Assert.That(query["currency_code"], Is.EqualTo("EUR"));
            Assert.That(authorization, Does.StartWith("OAuth realm=\"\""));
            Assert.That(authorization, Does.Contain("oauth_consumer_key=\"bl-consumer\""));
            Assert.That(authorization, Does.Contain("oauth_token=\"bl-token\""));
            Assert.That(authorization, Does.Contain("oauth_timestamp=\"1800000000\""));
            Assert.That(authorization, Does.Not.Contain("secret"));
        });
    }

    [Test]
    public async Task GetSoldPriceGuideAsync_ParsesStringPrices()
    {
        _handler.RespondJson(PriceUrl, """
            {
              "meta": { "description": "OK", "message": "OK", "code": 200 },
              "data": {
                "item": { "no": "75192-1", "type": "SET" },
                "new_or_used": "N",
                "currency_code": "EUR",
                "min_price": "650.0000",
                "max_price": "999.9900",
                "avg_price": "801.2500",
                "qty_avg_price": "789.5000",
                "unit_quantity": 14,
                "total_quantity": 15,
                "price_detail": []
              }
            }
            """);

        var guide = await CatalogClients.BrickLink(_handler)
            .GetSoldPriceGuideAsync("75192-1", isNew: true, "EUR", CancellationToken.None);

        Assert.That(guide, Is.EqualTo(new BrickLinkPriceGuide("N", "EUR", 650m, 999.99m, 801.25m, 789.5m, 14, 15)));
    }

    [Test]
    public async Task GetSoldPriceGuideAsync_MetaNotFound_ReturnsNull()
    {
        _handler.RespondJson(PriceUrl, """{ "meta": { "code": 404, "message": "RESOURCE_NOT_FOUND" } }""");

        var guide = await CatalogClients.BrickLink(_handler)
            .GetSoldPriceGuideAsync("75192-1", isNew: true, "EUR", CancellationToken.None);

        Assert.That(guide, Is.Null);
    }

    [Test]
    public async Task GetSoldPriceGuideAsync_HttpNotFound_ReturnsNull()
    {
        _handler.RespondStatus(PriceUrl, HttpStatusCode.NotFound);

        var guide = await CatalogClients.BrickLink(_handler)
            .GetSoldPriceGuideAsync("75192-1", isNew: true, "EUR", CancellationToken.None);

        Assert.That(guide, Is.Null);
    }

    [Test]
    public void GetSoldPriceGuideAsync_MetaError_Throws()
    {
        _handler.RespondJson(PriceUrl, """{ "meta": { "code": 401, "message": "BAD_OAUTH_REQUEST", "description": "Invalid signature" } }""");

        Assert.ThrowsAsync<HttpRequestException>(() => CatalogClients.BrickLink(_handler)
            .GetSoldPriceGuideAsync("75192-1", isNew: true, "EUR", CancellationToken.None));
    }

    [Test]
    public void GetSoldPriceGuideAsync_WithoutCredentials_ThrowsWithoutCallingBrickLink()
    {
        var client = CatalogClients.BrickLink(_handler, CatalogClients.Options(brickLinkConfigured: false));

        Assert.ThrowsAsync<CatalogNotConfiguredException>(() =>
            client.GetSoldPriceGuideAsync("75192-1", isNew: true, "EUR", CancellationToken.None));
        Assert.That(_handler.Requests, Is.Empty);
    }
}
