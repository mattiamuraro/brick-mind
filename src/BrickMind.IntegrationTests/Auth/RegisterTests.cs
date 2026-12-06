namespace BrickMind.IntegrationTests.Auth;

public class RegisterTests
{
    [Test]
    public async Task Register_WithValidData_Returns201WithUser()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var request = new RegisterRequest(TestUsers.UniqueEmail(), TestUsers.ValidPassword, "Mario");

        var response = await client.PostAsJsonAsync("/api/auth/register", request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.Location?.ToString(), Is.EqualTo("/api/auth/me"));
            Assert.That(user!.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(user.Email, Is.EqualTo(request.Email));
            Assert.That(user.DisplayName, Is.EqualTo("Mario"));
        });
    }

    [Test]
    public async Task Register_WithExistingEmail_Returns409Conflict()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var existing = await TestUsers.RegisterAsync(client);

        var response = await client.PostAsJsonAsync("/api/auth/register", existing with { DisplayName = "Altro" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.That(problem!.Code, Is.EqualTo("Users.EmailAlreadyInUse"));
    }

    [Test]
    public async Task Register_WithInvalidFields_Returns400WithFieldErrors()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("non-email", "x", ""));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.That(problem!.Errors!.Keys, Is.SupersetOf(new[] { "Email", "Password", "DisplayName" }));
    }

    [Test]
    public async Task Register_WithPasswordRejectedByIdentityPolicy_Returns400OnPassword()
    {
        using var client = AspireAppFixture.CreateApiClient();

        // Supera il validator (>= 8 caratteri) ma non la policy Identity (maiuscola + cifra).
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(TestUsers.UniqueEmail(), "passwordsemplice", "Mario"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.That(problem!.Errors!.Keys, Is.EquivalentTo(new[] { "Password" }));
    }
}
