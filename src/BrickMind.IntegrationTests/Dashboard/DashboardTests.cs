namespace BrickMind.IntegrationTests.Dashboard;

public class DashboardTests
{
    [Test]
    public async Task GetDashboard_AfterLogin_ReturnsDisplayNameAndUtcMemberSince()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var before = DateTime.UtcNow.AddMinutes(-1);
        await TestUsers.RegisterAndLoginAsync(client, "Toad");

        var response = await client.GetAsync("/api/dashboard");
        var raw = await response.Content.ReadAsStringAsync();
        var dashboard = await response.Content.ReadFromJsonAsync<DashboardResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(dashboard!.DisplayName, Is.EqualTo("Toad"));
            Assert.That(dashboard.MemberSinceUtc, Is.InRange(before, DateTime.UtcNow.AddMinutes(1)));
            // La data deve essere serializzata come UTC ("Z"), altrimenti il browser la interpreta come ora locale.
            Assert.That(raw, Does.Match("\"memberSinceUtc\":\"[^\"]+Z\""));
            Assert.That(dashboard.Parts.Total, Is.Zero);
            Assert.That(dashboard.Parts.Top, Is.Empty);
            Assert.That(dashboard.Parts.EstimatedValueEur, Is.Zero);
        });
    }

    [Test]
    public async Task GetDashboard_WithSets_ReturnsPartStats()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        // Set di esempio: metà "Brick 2 x 4" rossi e metà "Plate 2 x 4" neri, più ricambi esclusi.
        foreach (var request in new[] { new CreateUserSetRequest("10001", 2), new CreateUserSetRequest("10003") })
        {
            var created = await client.PostAsJsonAsync("/api/sets", request);
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());
        }

        var parts = (await client.GetFromJsonAsync<DashboardResponse>("/api/dashboard"))!.Parts;

        Assert.Multiple(() =>
        {
            Assert.That(parts.Total, Is.EqualTo(1250 * 2 + 320));
            Assert.That(parts.Top.Select(p => (p.PartNumber, p.Quantity)), Is.EqualTo(new[] { ("3001", 1410L), ("3020", 1410L) }));
            Assert.That(parts.EstimatedWeightGrams, Is.EqualTo(1410 * 2.29 + 1410 * 0.955).Within(0.1));
            Assert.That(parts.EstimatedStackHeightMeters, Is.EqualTo((1410 * 9.6 + 1410 * 3.2) / 1000).Within(0.01));
            Assert.That(parts.EstimatedValueEur, Is.EqualTo(1410 * 0.196m + 1410 * 0.112m));
        });
    }
}
