namespace BrickMind.IntegrationTests.Sets;

/// <summary>Il fixture configura il provider di catalogo "Sample" (set 10001-1 … 10004-1).</summary>
public class CatalogLookupTests
{
    [Test]
    public async Task Lookup_WithoutVariant_ReturnsSetWithPartsAndAvailability()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.GetAsync("/api/catalog/sets/10001");
        var set = await response.Content.ReadFromJsonAsync<CatalogSetResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(set!.SetNumber, Is.EqualTo("10001-1"));
            Assert.That(set.Name, Is.EqualTo("Sample Space Shuttle"));
            Assert.That(set.NumParts, Is.EqualTo(1250));
            Assert.That(set.IsAvailable, Is.True);
            Assert.That(set.Parts, Has.Count.EqualTo(3));
            Assert.That(set.Parts.Where(p => !p.IsSpare).Sum(p => p.Quantity), Is.EqualTo(1250));
        });
    }

    [Test]
    public async Task Lookup_UnknownSet_Returns404()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.GetAsync("/api/catalog/sets/99999");
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(problem!.Code, Is.EqualTo("Sets.NotFoundInCatalog"));
        });
    }

    [Test]
    public async Task Lookup_InvalidSetNumber_Returns400()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.GetAsync("/api/catalog/sets/abc--1");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Lookup_Anonymous_Returns401()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.GetAsync("/api/catalog/sets/10001");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Lookup_WithRefresh_UpdatesSyncTimestamp()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var first = await client.GetFromJsonAsync<CatalogSetResponse>("/api/catalog/sets/10004");
        var cached = await client.GetFromJsonAsync<CatalogSetResponse>("/api/catalog/sets/10004");
        var refreshed = await client.GetFromJsonAsync<CatalogSetResponse>("/api/catalog/sets/10004?refresh=true");

        Assert.Multiple(() =>
        {
            Assert.That(cached!.LastSyncedUtc, Is.EqualTo(first!.LastSyncedUtc));
            Assert.That(refreshed!.LastSyncedUtc, Is.GreaterThan(first.LastSyncedUtc));
            Assert.That(refreshed.IsAvailable, Is.Null);
        });
    }
}
