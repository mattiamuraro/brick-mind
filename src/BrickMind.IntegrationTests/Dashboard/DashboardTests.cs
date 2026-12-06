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
        });
    }
}
