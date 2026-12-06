using System.Net;
using System.Text.Json;
using System.Web;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Tests.TestDoubles;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class BricksetClientTests
{
    private const string GetSetsUrl = "https://brickset.com/api/v3.asmx/getSets";
    private const string GetImagesUrl = "https://brickset.com/api/v3.asmx/getAdditionalImages";

    private StubHttpMessageHandler _handler = null!;

    [SetUp]
    public void SetUp() => _handler = new StubHttpMessageHandler();

    [TearDown]
    public void TearDown() => _handler.Dispose();

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("  ", false)]
    [TestCase("key", true)]
    public void IsConfigured_DependsOnApiKey(string? apiKey, bool expected)
    {
        var client = CatalogClients.Brickset(_handler, CatalogClients.Options(bricksetKey: apiKey));

        Assert.That(client.IsConfigured, Is.EqualTo(expected));
    }

    [Test]
    public async Task GetSetAsync_SendsEncodedApiKeyAndSetNumber()
    {
        _handler.RespondJson(GetSetsUrl, """{ "status": "success", "matches": 0, "sets": [] }""");

        await CatalogClients.Brickset(_handler).GetSetAsync("75192-1", CancellationToken.None);

        var query = HttpUtility.ParseQueryString(_handler.Requests.Single().RequestUri!.Query);
        Assert.Multiple(() =>
        {
            Assert.That(query["apiKey"], Is.EqualTo(CatalogClients.BricksetKey));
            Assert.That(query["userHash"], Is.Empty);
            Assert.That(JsonDocument.Parse(query["params"]!).RootElement.GetProperty("setNumber").GetString(),
                Is.EqualTo("75192-1"));
        });
    }

    [Test]
    public async Task GetSetAsync_ParsesSet()
    {
        _handler.RespondJson(GetSetsUrl, """
            {
              "status": "success",
              "matches": 1,
              "sets": [
                {
                  "setID": 26725,
                  "number": "75192",
                  "numberVariant": 1,
                  "name": "Millennium Falcon",
                  "pieces": 7541,
                  "image": {
                    "thumbnailURL": "https://images.brickset.com/sets/small/75192-1.jpg",
                    "imageURL": "https://images.brickset.com/sets/images/75192-1.jpg"
                  },
                  "availability": "LEGO exclusive",
                  "launchDate": "2017-10-01T00:00:00Z",
                  "exitDate": null,
                  "LEGOCom": {
                    "US": { "retailPrice": 849.99, "dateFirstAvailable": "2017-10-01T00:00:00Z" },
                    "UK": { "retailPrice": 734.99, "dateFirstAvailable": "2017-10-01T00:00:00Z", "dateLastAvailable": "2020-01-01T00:00:00Z" },
                    "CA": {}
                  }
                }
              ]
            }
            """);

        var set = await CatalogClients.Brickset(_handler).GetSetAsync("75192-1", CancellationToken.None);

        Assert.That(set, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(set!.SetId, Is.EqualTo(26725));
            Assert.That(set.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(set.Pieces, Is.EqualTo(7541));
            Assert.That(set.Image?.ImageUrl, Is.EqualTo("https://images.brickset.com/sets/images/75192-1.jpg"));
            Assert.That(set.Availability, Is.EqualTo("LEGO exclusive"));
            Assert.That(set.LaunchDate, Is.EqualTo(new DateTime(2017, 10, 1, 0, 0, 0, DateTimeKind.Utc)));
            Assert.That(set.ExitDate, Is.Null);
            Assert.That(set.LegoCom!.Keys, Is.EquivalentTo(new[] { "US", "UK", "CA" }));
            Assert.That(set.LegoCom["US"].DateLastAvailable, Is.Null);
            Assert.That(set.LegoCom["UK"].DateLastAvailable, Is.EqualTo(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        });
    }

    [Test]
    public async Task GetSetAsync_NoMatches_ReturnsNull()
    {
        _handler.RespondJson(GetSetsUrl, """{ "status": "success", "matches": 0, "sets": [] }""");

        var set = await CatalogClients.Brickset(_handler).GetSetAsync("99999-1", CancellationToken.None);

        Assert.That(set, Is.Null);
    }

    [Test]
    public void ErrorStatusInBody_Throws()
    {
        // Brickset risponde 200 anche per gli errori applicativi (es. chiave non valida).
        _handler.RespondJson(GetSetsUrl, """{ "status": "error", "message": "Invalid API key" }""");

        var ex = Assert.ThrowsAsync<HttpRequestException>(() =>
            CatalogClients.Brickset(_handler).GetSetAsync("75192-1", CancellationToken.None));

        Assert.That(ex!.Message, Does.Contain("Invalid API key"));
    }

    [Test]
    public void HttpErrorStatus_Throws()
    {
        _handler.RespondStatus(GetSetsUrl, HttpStatusCode.ServiceUnavailable);

        Assert.ThrowsAsync<HttpRequestException>(() =>
            CatalogClients.Brickset(_handler).GetSetAsync("75192-1", CancellationToken.None));
    }

    [Test]
    public async Task GetAdditionalImagesAsync_ParsesImagesForSetId()
    {
        _handler.RespondJson(GetImagesUrl, """
            {
              "status": "success",
              "matches": 2,
              "additionalImages": [
                { "thumbnailURL": "https://images.brickset.com/t1.jpg", "imageURL": "https://images.brickset.com/1.jpg" },
                { "thumbnailURL": "https://images.brickset.com/t2.jpg", "imageURL": "https://images.brickset.com/2.jpg" }
              ]
            }
            """);

        var images = await CatalogClients.Brickset(_handler).GetAdditionalImagesAsync(26725, CancellationToken.None);

        var query = HttpUtility.ParseQueryString(_handler.Requests.Single().RequestUri!.Query);
        Assert.Multiple(() =>
        {
            Assert.That(images.Select(i => i.ImageUrl),
                Is.EqualTo(new[] { "https://images.brickset.com/1.jpg", "https://images.brickset.com/2.jpg" }));
            Assert.That(query["setID"], Is.EqualTo("26725"));
            Assert.That(query["apiKey"], Is.EqualTo(CatalogClients.BricksetKey));
        });
    }

    [Test]
    public async Task GetAdditionalImagesAsync_MissingList_ReturnsEmpty()
    {
        _handler.RespondJson(GetImagesUrl, """{ "status": "success", "matches": 0 }""");

        var images = await CatalogClients.Brickset(_handler).GetAdditionalImagesAsync(1, CancellationToken.None);

        Assert.That(images, Is.Empty);
    }
}
