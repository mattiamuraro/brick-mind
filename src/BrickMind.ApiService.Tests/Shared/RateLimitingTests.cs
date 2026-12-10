using System.Net;
using System.Security.Claims;
using BrickMind.ApiService.Shared;
using Microsoft.AspNetCore.Http;

namespace BrickMind.ApiService.Tests.Shared;

public class RateLimitingTests
{
    [Test]
    public void UserPartition_AuthenticatedUser_UsesTheUserId()
    {
        var userId = Guid.NewGuid();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "cookie"))
        };
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");

        Assert.That(RateLimitingExtensions.UserPartition(context), Is.EqualTo($"user:{userId}"));
    }

    [Test]
    public void UserPartition_Anonymous_FallsBackToTheAddress()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");

        Assert.That(RateLimitingExtensions.UserPartition(context), Is.EqualTo("ip:10.0.0.1"));
    }

    [Test]
    public void ClientAddress_Unknown_IsStable()
    {
        var context = new DefaultHttpContext();

        Assert.That(RateLimitingExtensions.ClientAddress(context), Is.EqualTo(IPAddress.None.ToString()));
    }

    [Test]
    public void Defaults_AreEnabledAndPositive()
    {
        var options = new RateLimitingOptions();

        Assert.Multiple(() =>
        {
            Assert.That(options.Enabled, Is.True);
            Assert.That(options.AuthPermitLimit, Is.GreaterThan(0));
            Assert.That(options.RecognitionPermitLimit, Is.GreaterThan(0));
            Assert.That(options.PlaygroundPermitLimit, Is.GreaterThan(0));
        });
    }
}
