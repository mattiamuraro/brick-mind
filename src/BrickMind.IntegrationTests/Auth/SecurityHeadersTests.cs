namespace BrickMind.IntegrationTests.Auth;

/// <summary>Intestazioni di sicurezza su ogni risposta dell'API (anche sugli errori).</summary>
public class SecurityHeadersTests
{
    [TestCase("/api/auth/me")]
    [TestCase("/health")]
    public async Task Response_HasSecurityHeaders(string url)
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.GetAsync(url);

        var csp = string.Join(';', response.Headers.GetValues("Content-Security-Policy"));
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
            Assert.That(response.Headers.GetValues("X-Frame-Options"), Is.EqualTo(new[] { "DENY" }));
            Assert.That(csp, Does.Contain("default-src 'none'"));
            Assert.That(csp, Does.Contain("sandbox"));
        });
    }
}
