using System.Net;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class ExternalSetCatalogSourceTests
{
    private const string RebrickableSetUrl = "https://rebrickable.com/api/v3/lego/sets/75192-1/";
    private const string RebrickablePartsUrl = "https://rebrickable.com/api/v3/lego/sets/75192-1/parts/";
    private const string BricksetUrl = "https://brickset.com/";
    private const string BricksetSetsUrl = "https://brickset.com/api/v3.asmx/getSets";
    private const string BricksetImagesUrl = "https://brickset.com/api/v3.asmx/getAdditionalImages";

    private const string RebrickableCover = "https://cdn.rebrickable.com/75192-1.jpg";
    private const string BricksetCover = "https://images.brickset.com/75192-1.jpg";

    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private StubHttpMessageHandler _handler = null!;

    [SetUp]
    public void SetUp() => _handler = new StubHttpMessageHandler();

    [TearDown]
    public void TearDown() => _handler.Dispose();

    private ExternalSetCatalogSource CreateSource(string? bricksetKey = CatalogClients.BricksetKey)
    {
        var options = CatalogClients.Options(bricksetKey: bricksetKey);
        return new ExternalSetCatalogSource(
            CatalogClients.Rebrickable(_handler, options),
            CatalogClients.Brickset(_handler, options),
            new FakeTimeProvider(Now),
            NullLogger<ExternalSetCatalogSource>.Instance);
    }

    private void SetUpRebrickable(string? imageUrl = RebrickableCover)
    {
        var image = imageUrl is null ? "null" : $"\"{imageUrl}\"";
        _handler
            .RespondJson(RebrickablePartsUrl, """
                {
                  "count": 2,
                  "next": null,
                  "results": [
                    {
                      "part": { "part_num": "3001", "name": "Brick 2 x 4", "part_img_url": "https://cdn.rebrickable.com/3001.jpg" },
                      "color": { "id": 4, "name": "Red", "rgb": "C91A09" },
                      "quantity": 12,
                      "is_spare": false
                    },
                    {
                      "part": { "part_num": "3023", "name": "Plate 1 x 2", "part_img_url": null },
                      "color": { "id": 0, "name": "Black", "rgb": "05131D" },
                      "quantity": 1,
                      "is_spare": true
                    }
                  ]
                }
                """)
            .RespondJson(RebrickableSetUrl, $$"""
                { "set_num": "75192-1", "name": "Millennium Falcon", "year": 2017, "num_parts": 7541, "set_img_url": {{image}} }
                """);
    }

    private void SetUpBrickset(string exitDate = "null", string? coverUrl = BricksetCover)
    {
        var image = coverUrl is null ? "null" : $$"""{ "imageURL": "{{coverUrl}}" }""";
        _handler
            .RespondJson(BricksetSetsUrl, $$"""
                {
                  "status": "success",
                  "matches": 1,
                  "sets": [
                    { "setID": 26725, "name": "Millennium Falcon", "image": {{image}}, "launchDate": "2017-10-01T00:00:00Z", "exitDate": {{exitDate}} }
                  ]
                }
                """)
            .RespondJson(BricksetImagesUrl, """
                {
                  "status": "success",
                  "additionalImages": [
                    { "imageURL": "https://images.brickset.com/extra-1.jpg" },
                    { "imageURL": null },
                    { "imageURL": "https://images.brickset.com/extra-2.jpg" }
                  ]
                }
                """);
    }

    [Test]
    public async Task FindAsync_CombinesRebrickableAndBrickset()
    {
        SetUpRebrickable();
        SetUpBrickset(exitDate: "\"2025-12-31T00:00:00Z\"");

        var data = await CreateSource().FindAsync("75192-1", CancellationToken.None);

        Assert.That(data, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(data!.SetNumber, Is.EqualTo("75192-1"));
            Assert.That(data.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(data.Year, Is.EqualTo(2017));
            Assert.That(data.NumParts, Is.EqualTo(7541));
            Assert.That(data.ImageUrl, Is.EqualTo(RebrickableCover));
            // Uscito dal mercato prima di "Now".
            Assert.That(data.IsAvailable, Is.False);
            Assert.That(data.ImageUrls, Is.EqualTo(new[]
            {
                RebrickableCover,
                BricksetCover,
                "https://images.brickset.com/extra-1.jpg",
                "https://images.brickset.com/extra-2.jpg"
            }));
            Assert.That(data.Parts, Is.EqualTo(new[]
            {
                new ExternalSetPart("3001", "Brick 2 x 4", "Red", "C91A09", 12, false, "https://cdn.rebrickable.com/3001.jpg"),
                new ExternalSetPart("3023", "Plate 1 x 2", "Black", "05131D", 1, true, null)
            }));
            Assert.That(_handler.RequestsTo(BricksetImagesUrl).Single().RequestUri!.Query, Does.Contain("setID=26725"));
        });
    }

    [Test]
    public async Task FindAsync_WithoutRebrickableImage_UsesBricksetCover()
    {
        SetUpRebrickable(imageUrl: null);
        SetUpBrickset();

        var data = await CreateSource().FindAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(data!.ImageUrl, Is.EqualTo(BricksetCover));
            Assert.That(data.ImageUrls[0], Is.EqualTo(BricksetCover));
        });
    }

    [Test]
    public async Task FindAsync_WithoutAnyImage_HasNoCover()
    {
        SetUpRebrickable(imageUrl: null);

        var data = await CreateSource(bricksetKey: null).FindAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(data!.ImageUrl, Is.Null);
            Assert.That(data.ImageUrls, Is.Empty);
        });
    }

    [Test]
    public async Task FindAsync_SetNotOnRebrickable_ReturnsNullWithoutOtherCalls()
    {
        _handler.RespondStatus(RebrickableSetUrl, HttpStatusCode.NotFound);

        var data = await CreateSource().FindAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(data, Is.Null);
            Assert.That(_handler.Requests, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task FindAsync_BricksetNotConfigured_AvailabilityUnknownAndNoBricksetCalls()
    {
        SetUpRebrickable();

        var data = await CreateSource(bricksetKey: null).FindAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(data!.IsAvailable, Is.Null);
            Assert.That(data.ImageUrls, Is.EqualTo(new[] { RebrickableCover }));
            Assert.That(_handler.RequestsTo(BricksetUrl), Is.Empty);
        });
    }

    [Test]
    public async Task FindAsync_BricksetFails_StillReturnsSetWithUnknownAvailability()
    {
        SetUpRebrickable();
        _handler.RespondJson(BricksetSetsUrl, """{ "status": "error", "message": "Invalid API key" }""");

        var data = await CreateSource().FindAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(data!.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(data.Parts, Has.Count.EqualTo(2));
            Assert.That(data.IsAvailable, Is.Null);
            Assert.That(data.ImageUrls, Is.EqualTo(new[] { RebrickableCover }));
        });
    }

    [Test]
    public async Task FindAsync_BricksetUnreachable_StillReturnsSet()
    {
        SetUpRebrickable();
        _handler.Throw(BricksetUrl, new HttpRequestException("connessione rifiutata"));

        var data = await CreateSource().FindAsync("75192-1", CancellationToken.None);

        Assert.That(data!.IsAvailable, Is.Null);
    }

    [Test]
    public async Task FindAsync_SetMissingOnBrickset_AvailabilityUnknown()
    {
        SetUpRebrickable();
        _handler.RespondJson(BricksetSetsUrl, """{ "status": "success", "matches": 0, "sets": [] }""");

        var data = await CreateSource().FindAsync("75192-1", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(data!.IsAvailable, Is.Null);
            Assert.That(_handler.RequestsTo(BricksetImagesUrl), Is.Empty);
        });
    }

    [Test]
    public void FindAsync_RebrickablePartsFail_Throws()
    {
        // Senza inventario il set sarebbe incompleto: l'errore risale al chiamante (che userà la cache).
        _handler
            .RespondStatus(RebrickablePartsUrl, HttpStatusCode.InternalServerError)
            .RespondJson(RebrickableSetUrl, """{ "set_num": "75192-1", "name": "Millennium Falcon", "num_parts": 7541 }""");

        Assert.ThrowsAsync<HttpRequestException>(() => CreateSource(bricksetKey: null).FindAsync("75192-1", CancellationToken.None));
    }

    [Test]
    public void FindAsync_RebrickableNotConfigured_Throws()
    {
        var options = CatalogClients.Options(rebrickableKey: null);
        var source = new ExternalSetCatalogSource(
            CatalogClients.Rebrickable(_handler, options),
            CatalogClients.Brickset(_handler, options),
            new FakeTimeProvider(Now),
            NullLogger<ExternalSetCatalogSource>.Instance);

        Assert.ThrowsAsync<CatalogNotConfiguredException>(() => source.FindAsync("75192-1", CancellationToken.None));
    }

    [Test]
    public async Task SearchAsync_MapsRebrickableResultsWithoutCallingBrickset()
    {
        _handler.RespondJson("https://rebrickable.com/api/v3/lego/sets/?", """
            {
              "count": 2,
              "next": null,
              "results": [
                { "set_num": "10294-1", "name": "Titanic", "year": 2021, "num_parts": 9092, "set_img_url": "https://cdn.rebrickable.com/10294-1.jpg" },
                { "set_num": "5007000-1", "name": "Titanic Key Chain", "year": null, "num_parts": 0, "set_img_url": null }
              ]
            }
            """);

        var results = await CreateSource().SearchAsync("Titanic", 3, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(results, Is.EqualTo(new[]
            {
                new CatalogSearchResult("10294-1", "Titanic", 2021, 9092, "https://cdn.rebrickable.com/10294-1.jpg"),
                new CatalogSearchResult("5007000-1", "Titanic Key Chain", null, 0, null)
            }));
            Assert.That(_handler.RequestsTo(BricksetUrl), Is.Empty);
        });
    }

    [Test]
    public void SearchAsync_RebrickableFails_Throws()
    {
        _handler.RespondStatus("https://rebrickable.com/api/v3/lego/sets/?", HttpStatusCode.ServiceUnavailable);

        Assert.ThrowsAsync<HttpRequestException>(() => CreateSource().SearchAsync("Titanic", 3, CancellationToken.None));
    }

    [Test]
    public void SearchAsync_RebrickableNotConfigured_Throws()
    {
        var options = CatalogClients.Options(rebrickableKey: null);
        var source = new ExternalSetCatalogSource(
            CatalogClients.Rebrickable(_handler, options),
            CatalogClients.Brickset(_handler, options),
            new FakeTimeProvider(Now),
            NullLogger<ExternalSetCatalogSource>.Instance);

        Assert.ThrowsAsync<CatalogNotConfiguredException>(() => source.SearchAsync("Titanic", 3, CancellationToken.None));
    }
}
