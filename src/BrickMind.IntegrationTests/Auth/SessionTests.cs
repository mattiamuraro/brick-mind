namespace BrickMind.IntegrationTests.Auth;

public class SessionTests
{
    [TestCase("/api/auth/me")]
    [TestCase("/api/dashboard")]
    public async Task ProtectedEndpoint_WithoutCookie_Returns401(string url)
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.GetAsync(url);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Logout_WithoutCookie_Returns401()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.PostAsync("/api/auth/logout", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Me_AfterLogin_ReturnsCurrentUser()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var user = await TestUsers.RegisterAndLoginAsync(client, "Peach");

        var me = await client.GetFromJsonAsync<UserResponse>("/api/auth/me");

        Assert.Multiple(() =>
        {
            Assert.That(me!.Email, Is.EqualTo(user.Email));
            Assert.That(me.DisplayName, Is.EqualTo("Peach"));
        });
    }

    [Test]
    public async Task Logout_InvalidatesSession()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var logout = await client.PostAsync("/api/auth/logout", null);
        var me = await client.GetAsync("/api/auth/me");

        Assert.Multiple(() =>
        {
            Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        });
    }

    [Test]
    public async Task Sessions_AreIsolatedBetweenUsers()
    {
        using var first = AspireAppFixture.CreateApiClient();
        using var second = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(first, "Primo");
        await TestUsers.RegisterAndLoginAsync(second, "Secondo");

        var firstMe = await first.GetFromJsonAsync<UserResponse>("/api/auth/me");
        var secondMe = await second.GetFromJsonAsync<UserResponse>("/api/auth/me");

        Assert.Multiple(() =>
        {
            Assert.That(firstMe!.DisplayName, Is.EqualTo("Primo"));
            Assert.That(secondMe!.DisplayName, Is.EqualTo("Secondo"));
        });
    }
}
