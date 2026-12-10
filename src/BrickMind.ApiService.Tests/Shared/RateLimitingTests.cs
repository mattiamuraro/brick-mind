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
            Assert.That(options.CatalogPermitLimit, Is.GreaterThan(0));
        });
    }

    [TestCase("203.0.113.7", "203.0.113.7")]
    [TestCase("127.0.0.1", "198.51.100.1")]
    [TestCase("172.18.0.5", "198.51.100.1")]
    public async Task ForwardedFor_IsTrustedOnlyFromKnownProxies(string remote, string expected)
    {
        var options = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions();
        RateLimitingExtensions.ConfigureForwardedHeaders(options, new RateLimitingOptions());
        string? seen = null;
        var middleware = new Microsoft.AspNetCore.HttpOverrides.ForwardedHeadersMiddleware(
            context =>
            {
                seen = context.Connection.RemoteIpAddress?.ToString();
                return Task.CompletedTask;
            },
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
            Microsoft.Extensions.Options.Options.Create(options));
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.1";

        await middleware.Invoke(context);

        Assert.That(seen, Is.EqualTo(expected));
    }

    [Test]
    public void ForwardedFor_ConfiguredNetworksReplaceTheDefaults()
    {
        var options = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions();
        RateLimitingExtensions.ConfigureForwardedHeaders(options, new RateLimitingOptions { TrustedProxyNetworks = ["10.1.0.0/16"] });

        Assert.That(options.KnownIPNetworks, Is.EqualTo(new[] { System.Net.IPNetwork.Parse("10.1.0.0/16") }));
    }
}
