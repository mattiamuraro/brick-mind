using System.Net;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground.BuildEngine;

/// <summary>
/// Il client del motore non usa la resilienza standard dei service defaults (che ritenta anche gli errori
/// 500 e dopo un timeout): ritenta solo quando il motore non è raggiungibile o si sta riavviando.
/// </summary>
public class BuildEngineResilienceTests
{
    private static ServiceProvider Build(StubHttpMessageHandler stub)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // Come in BrickMind.ServiceDefaults: resilienza standard su tutti i client.
        services.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        services.AddPlayground(new ConfigurationBuilder().Build());
        services.AddHttpClient<IBuildEngine, BuildEngineClient>()
            .ConfigureHttpClient(c => c.BaseAddress = new Uri("http://engine"))
            .ConfigurePrimaryHttpMessageHandler(() => stub);
        return services.BuildServiceProvider();
    }

    private static Task RenderAsync(ServiceProvider provider) =>
        provider.GetRequiredService<IBuildEngine>()
            .RenderAsync(new EngineRenderRequest("Faro", [], null), CancellationToken.None);

    [Test]
    public async Task ServerError_IsNotRetried()
    {
        var stub = new StubHttpMessageHandler().RespondStatus("http://engine/", HttpStatusCode.InternalServerError);
        await using var provider = Build(stub);

        await RenderAsync(provider);

        Assert.That(stub.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task EngineRestarting_IsRetried()
    {
        var stub = new StubHttpMessageHandler().RespondStatus("http://engine/", HttpStatusCode.ServiceUnavailable);
        await using var provider = Build(stub);

        await RenderAsync(provider);

        Assert.That(stub.Requests, Has.Count.EqualTo(3), "una richiesta e due nuovi tentativi");
    }

    [TestCase(HttpStatusCode.BadGateway, true)]
    [TestCase(HttpStatusCode.ServiceUnavailable, true)]
    [TestCase(HttpStatusCode.GatewayTimeout, true)]
    [TestCase(HttpStatusCode.InternalServerError, false)]
    [TestCase(HttpStatusCode.UnprocessableEntity, false)]
    [TestCase(HttpStatusCode.OK, false)]
    public void IsTransient_ByStatus(HttpStatusCode status, bool expected)
    {
        var outcome = Polly.Outcome.FromResult(new HttpResponseMessage(status));

        Assert.That(PlaygroundServiceCollectionExtensions.IsTransient(outcome), Is.EqualTo(expected));
    }

    [Test]
    public void IsTransient_ConnectionError()
    {
        var outcome = Polly.Outcome.FromException<HttpResponseMessage>(new HttpRequestException("rifiutata"));

        Assert.That(PlaygroundServiceCollectionExtensions.IsTransient(outcome), Is.True);
    }

    [Test]
    public void DefaultTimeout_AllowsLongBuilds() =>
        Assert.That(new PlaygroundOptions().BuildEngineTimeout, Is.GreaterThanOrEqualTo(TimeSpan.FromMinutes(1)));
}
