using BrickMind.ApiService.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BrickMind.ApiService.Tests.Shared;

public class EndpointRateLimitingTests
{
    /// <summary>Endpoint che usano modelli locali o provider esterni, o che accettano credenziali.</summary>
    private static readonly Dictionary<string, string> Expected = new()
    {
        ["Register"] = RateLimitPolicies.Auth,
        ["Login"] = RateLimitPolicies.Auth,
        ["RecognizeSet"] = RateLimitPolicies.Recognition,
        ["RecognizePart"] = RateLimitPolicies.Recognition,
        ["LookupCatalogSet"] = RateLimitPolicies.Catalog,
        ["GetSetPriceComparison"] = RateLimitPolicies.Catalog,
        ["GetPartMarket"] = RateLimitPolicies.Catalog,
        ["CreatePlaygroundProject"] = RateLimitPolicies.Playground,
        ["SendPlaygroundMessage"] = RateLimitPolicies.Playground,
        ["GeneratePlaygroundDraft"] = RateLimitPolicies.Playground,
        ["GeneratePlaygroundBuild"] = RateLimitPolicies.Playground,
        ["RetryPlaygroundJob"] = RateLimitPolicies.Playground
    };

    [Test]
    public async Task Endpoints_UseTheExpectedRateLimitPolicy()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddFeatures(typeof(Program).Assembly);
        await using var app = builder.Build();
        foreach (var endpoint in app.Services.GetServices<IEndpoint>())
        {
            endpoint.MapEndpoint(app);
        }

        var policies = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null)
            .ToDictionary(
                e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName,
                e => e.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);

        Assert.Multiple(() =>
        {
            foreach (var (name, policy) in policies)
            {
                Assert.That(policy, Is.EqualTo(Expected.GetValueOrDefault(name)), name);
            }

            Assert.That(policies.Keys, Is.SupersetOf(Expected.Keys));
        });
    }
}
