namespace BrickMind.IntegrationTests.Auth;

public class LoginTests
{
    [Test]
    public async Task Login_WithValidCredentials_Returns200AndSetsHttpOnlyAuthCookie()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var user = await TestUsers.RegisterAsync(client, "Luigi");

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, user.Password));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await response.Content.ReadFromJsonAsync<UserResponse>();
        var setCookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("brickmind.auth="));
        Assert.Multiple(() =>
        {
            Assert.That(body!.Email, Is.EqualTo(user.Email));
            Assert.That(body.DisplayName, Is.EqualTo("Luigi"));
            Assert.That(setCookie, Does.Contain("httponly").IgnoreCase);
            Assert.That(setCookie, Does.Contain("secure").IgnoreCase);
            Assert.That(setCookie, Does.Contain("samesite=strict").IgnoreCase);
        });
    }

    [Test]
    public async Task Login_WithWrongPassword_Returns401InvalidCredentials()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var user = await TestUsers.RegisterAsync(client);

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, "Sbagliata123"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Multiple(() =>
        {
            Assert.That(problem!.Code, Is.EqualTo("Users.InvalidCredentials"));
            Assert.That(response.Headers.Contains("Set-Cookie"), Is.False);
        });
    }

    [Test]
    public async Task Login_WithUnknownEmail_Returns401InvalidCredentials()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(TestUsers.UniqueEmail(), TestUsers.ValidPassword));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.That(problem!.Code, Is.EqualTo("Users.InvalidCredentials"));
    }

    [Test]
    public async Task Login_WithInvalidPayload_Returns400()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("", ""));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.That(problem!.Errors!.Keys, Is.SupersetOf(new[] { "Email", "Password" }));
    }

    [Test]
    public async Task Login_AfterFiveFailedAttempts_LocksOutEvenWithCorrectPassword()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var user = await TestUsers.RegisterAsync(client);

        for (var i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, "Sbagliata123"));
        }

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, user.Password));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.That(problem!.Code, Is.EqualTo("Users.LockedOut"));
    }
}
