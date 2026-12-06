namespace BrickMind.IntegrationTests.Web;

/// <summary>Verifica il frontend Angular e il proxy /api del dev server verso l'apiservice.</summary>
public class WebFrontendTests
{
    [Test]
    public async Task Root_ServesAngularApp()
    {
        using var client = AspireAppFixture.CreateWebClient();

        var response = await client.GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain("<bm-root"));
        });
    }

    [Test]
    public async Task ApiProxy_ForwardsUnauthenticatedRequestToApi()
    {
        using var client = AspireAppFixture.CreateWebClient();

        var response = await client.GetAsync("/api/auth/me");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task ApiProxy_FullLoginFlowThroughFrontendOrigin()
    {
        using var client = AspireAppFixture.CreateWebClient();
        var user = await TestUsers.RegisterAsync(client, "Yoshi");

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, user.Password));
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // I browser inviano i cookie Secure anche a http://localhost (contesto sicuro), mentre
        // CookieContainer di .NET no: inoltriamo il cookie a mano come farebbe il browser.
        var authCookie = login.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("brickmind.auth="))
            .Split(';')[0];

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/dashboard");
        request.Headers.Add("Cookie", authCookie);
        var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dashboard = await response.Content.ReadFromJsonAsync<DashboardResponse>();
        Assert.That(dashboard!.DisplayName, Is.EqualTo("Yoshi"));
    }
}
