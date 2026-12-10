using System.Security.Claims;
using BrickMind.ApiService.Shared;
using Microsoft.AspNetCore.Http;

namespace BrickMind.ApiService.Tests.Shared;

public class CurrentUserTests
{
    [Test]
    public async Task BindAsync_WithTheUserIdClaim_ReturnsTheUser()
    {
        var id = Guid.NewGuid();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "Test"))
        };

        var user = await CurrentUser.BindAsync(context);

        Assert.That(user, Is.EqualTo(new CurrentUser(id)));
    }

    [TestCase(null)]
    [TestCase("non-un-guid")]
    public async Task BindAsync_WithoutAValidClaim_ReturnsNull(string? claim)
    {
        var claims = claim is null ? Array.Empty<Claim>() : [new Claim(ClaimTypes.NameIdentifier, claim)];
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) };

        var user = await CurrentUser.BindAsync(context);

        Assert.That(user, Is.Null);
    }
}
