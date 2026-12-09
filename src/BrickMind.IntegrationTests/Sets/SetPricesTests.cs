namespace BrickMind.IntegrationTests.Sets;

/// <summary>Il fixture configura il provider di catalogo "Sample", che ha anche prezzi fittizi.</summary>
public class SetPricesTests
{
    [Test]
    public async Task Prices_ReturnRetailCollectorAndLooseParts()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.GetAsync("/api/catalog/sets/10002/prices");
        var prices = await response.Content.ReadFromJsonAsync<SetPriceComparisonResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(prices!.SetNumber, Is.EqualTo("10002-1"));
            Assert.That(prices.Retail?.Amount, Is.EqualTo(199.99m));
            Assert.That(prices.Collector?.NewAverage, Is.EqualTo(349.90m));
            Assert.That(prices.LooseParts.Currency, Is.EqualTo("EUR"));
            Assert.That(prices.LooseParts.PartCount, Is.EqualTo(2300));
            Assert.That(prices.LooseParts.Amount, Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task Prices_UnknownSet_Returns404()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.GetAsync("/api/catalog/sets/99999/prices");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Prices_Anonymous_Returns401()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.GetAsync("/api/catalog/sets/10002/prices");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
