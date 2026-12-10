using System.Net;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Tests.TestDoubles;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class RebrickableClientTests
{
    private const string SetUrl = "https://rebrickable.com/api/v3/lego/sets/75192-1/";
    private const string PartsUrl = "https://rebrickable.com/api/v3/lego/sets/75192-1/parts/";

    private const string SetJson = """
        {
          "set_num": "75192-1",
          "name": "Millennium Falcon",
          "year": 2017,
          "theme_id": 171,
          "num_parts": 7541,
          "set_img_url": "https://cdn.rebrickable.com/media/sets/75192-1.jpg",
          "set_url": "https://rebrickable.com/sets/75192-1/",
          "last_modified_dt": "2023-01-01T00:00:00Z"
        }
        """;

    private StubHttpMessageHandler _handler = null!;

    [SetUp]
    public void SetUp() => _handler = new StubHttpMessageHandler();

    [TearDown]
    public void TearDown() => _handler.Dispose();

    [Test]
    public async Task GetSetAsync_ParsesSnakeCaseResponse()
    {
        _handler.RespondJson(SetUrl, SetJson);

        var set = await CatalogClients.Rebrickable(_handler).GetSetAsync("75192-1", CancellationToken.None);

        Assert.That(set, Is.EqualTo(new RebrickableSet(
            "75192-1", "Millennium Falcon", 2017, 7541, "https://cdn.rebrickable.com/media/sets/75192-1.jpg")));
    }

    [Test]
    public async Task SearchSetsAsync_EscapesTextAndOrdersByParts()
    {
        _handler.RespondJson("https://rebrickable.com/api/v3/lego/sets/?", $$"""{"count":1,"next":null,"results":[{{SetJson}}]}""");

        var sets = await CatalogClients.Rebrickable(_handler).SearchSetsAsync("Millennium Falcon & co", 3, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(sets.Single().SetNum, Is.EqualTo("75192-1"));
            Assert.That(
                _handler.Requests.Single().RequestUri!.AbsoluteUri,
                Is.EqualTo("https://rebrickable.com/api/v3/lego/sets/?search=Millennium%20Falcon%20%26%20co&ordering=-num_parts&page_size=3"));
        });
    }

    [Test]
    public async Task GetSetAsync_SendsApiKeyInAuthorizationHeader()
    {
        _handler.RespondJson(SetUrl, SetJson);

        await CatalogClients.Rebrickable(_handler).GetSetAsync("75192-1", CancellationToken.None);

        var request = _handler.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(request.RequestUri!.AbsoluteUri, Is.EqualTo(SetUrl));
            Assert.That(request.Headers.GetValues("Authorization"), Is.EqualTo(new[] { $"key {CatalogClients.RebrickableKey}" }));
        });
    }

    [Test]
    public async Task GetSetAsync_EscapesSetNumber()
    {
        _handler.RespondStatus("https://rebrickable.com/", HttpStatusCode.NotFound);

        await CatalogClients.Rebrickable(_handler).GetSetAsync("a/b?c", CancellationToken.None);

        Assert.That(_handler.Requests.Single().RequestUri!.AbsoluteUri,
            Is.EqualTo("https://rebrickable.com/api/v3/lego/sets/a%2Fb%3Fc/"));
    }

    [Test]
    public async Task GetSetAsync_NotFound_ReturnsNull()
    {
        _handler.RespondStatus(SetUrl, HttpStatusCode.NotFound);

        var set = await CatalogClients.Rebrickable(_handler).GetSetAsync("75192-1", CancellationToken.None);

        Assert.That(set, Is.Null);
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public void GetSetAsync_ErrorStatus_Throws(HttpStatusCode status)
    {
        _handler.RespondStatus(SetUrl, status);

        Assert.ThrowsAsync<HttpRequestException>(() =>
            CatalogClients.Rebrickable(_handler).GetSetAsync("75192-1", CancellationToken.None));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void MissingApiKey_ThrowsWithoutCallingTheService(string? apiKey)
    {
        var client = CatalogClients.Rebrickable(_handler, CatalogClients.Options(rebrickableKey: apiKey));

        Assert.Multiple(() =>
        {
            Assert.ThrowsAsync<CatalogNotConfiguredException>(() => client.GetSetAsync("75192-1", CancellationToken.None));
            Assert.ThrowsAsync<CatalogNotConfiguredException>(() => client.GetSetPartsAsync("75192-1", CancellationToken.None));
            Assert.That(_handler.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task GetSetPartsAsync_FollowsPaginationAndParsesParts()
    {
        const string page2Url = "https://rebrickable.com/api/v3/lego/sets/75192-1/parts/?page=2&page_size=1000";
        _handler
            .RespondJson(page2Url, """
                {
                  "count": 2,
                  "next": null,
                  "results": [
                    {
                      "part": { "part_num": "3023", "name": "Plate 1 x 2", "part_img_url": null },
                      "color": { "id": 0, "name": "Black", "rgb": "05131D", "is_trans": false },
                      "quantity": 4,
                      "is_spare": true
                    }
                  ]
                }
                """)
            .RespondJson(PartsUrl, $$"""
                {
                  "count": 2,
                  "next": "{{page2Url}}",
                  "results": [
                    {
                      "id": 1,
                      "part": { "part_num": "3001", "name": "Brick 2 x 4", "part_img_url": "https://cdn.rebrickable.com/3001.jpg" },
                      "color": { "id": 4, "name": "Red", "rgb": "C91A09", "is_trans": false },
                      "quantity": 12,
                      "is_spare": false,
                      "element_id": "300121"
                    }
                  ]
                }
                """);

        var parts = await CatalogClients.Rebrickable(_handler).GetSetPartsAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(parts, Is.EqualTo(new[]
            {
                new RebrickableInventoryPart(
                    new RebrickablePart("3001", "Brick 2 x 4", "https://cdn.rebrickable.com/3001.jpg"),
                    new RebrickableColor(4, "Red", "C91A09"),
                    12,
                    false),
                new RebrickableInventoryPart(
                    new RebrickablePart("3023", "Plate 1 x 2", null),
                    new RebrickableColor(0, "Black", "05131D"),
                    4,
                    true)
            }));
            Assert.That(_handler.Requests[0].RequestUri!.Query, Does.Contain("page_size=1000"));
            Assert.That(_handler.Requests, Has.Count.EqualTo(2));
            Assert.That(_handler.Requests.All(r => r.Headers.Contains("Authorization")), Is.True);
        });
    }

    [Test]
    public async Task GetSetPartsAsync_EmptyInventory_ReturnsEmptyList()
    {
        _handler.RespondJson(PartsUrl, """{ "count": 0, "next": null, "results": [] }""");

        var parts = await CatalogClients.Rebrickable(_handler).GetSetPartsAsync("75192-1", CancellationToken.None);

        Assert.That(parts, Is.Empty);
    }

    [Test]
    public void GetSetPartsAsync_ErrorOnSecondPage_Throws()
    {
        const string page2Url = "https://rebrickable.com/api/v3/lego/sets/75192-1/parts/?page=2";
        _handler
            .RespondStatus(page2Url, HttpStatusCode.TooManyRequests)
            .RespondJson(PartsUrl, $$"""{ "count": 2, "next": "{{page2Url}}", "results": [] }""");

        Assert.ThrowsAsync<HttpRequestException>(() =>
            CatalogClients.Rebrickable(_handler).GetSetPartsAsync("75192-1", CancellationToken.None));
    }

    [TestCase("https://evil.example/api/v3/lego/sets/75192-1/parts/?page=2")]
    [TestCase("http://rebrickable.com/api/v3/lego/sets/75192-1/parts/?page=2")]
    [TestCase("https://rebrickable.com.evil.example/api/v3/?page=2")]
    [TestCase("https://rebrickable.com/other/?page=2")]
    [TestCase("lego/sets/75192-1/parts/?page=2")]
    public void GetSetPartsAsync_NextOutsideTheApi_IsNotFollowed(string next)
    {
        _handler.RespondJson(PartsUrl, $$"""{ "count": 2, "next": "{{next}}", "results": [] }""");

        Assert.ThrowsAsync<HttpRequestException>(() =>
            CatalogClients.Rebrickable(_handler).GetSetPartsAsync("75192-1", CancellationToken.None));
        Assert.That(_handler.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public void GetSetPartsAsync_EndlessPagination_Stops()
    {
        _handler.RespondJson(PartsUrl, $$"""{ "count": 2, "next": "{{PartsUrl}}?page=2", "results": [] }""");

        Assert.ThrowsAsync<HttpRequestException>(() =>
            CatalogClients.Rebrickable(_handler).GetSetPartsAsync("75192-1", CancellationToken.None));
        Assert.That(_handler.Requests, Has.Count.EqualTo(RebrickableClient.MaxPartsPages));
    }
}
