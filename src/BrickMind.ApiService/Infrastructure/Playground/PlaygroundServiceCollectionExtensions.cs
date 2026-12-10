using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Infrastructure.Recognition;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace BrickMind.ApiService.Infrastructure.Playground;

public static class PlaygroundServiceCollectionExtensions
{
    /// <summary>Sorgente OpenTelemetry delle chiamate al modello (visibili nella dashboard di Aspire).</summary>
    public const string TelemetrySourceName = "BrickMind.Playground";

    /// <summary>
    /// Registra il progettista scelto con <c>Playground:Provider</c>, il client del motore di costruzione
    /// e l'inventario dei pezzi dell'utente.
    /// Il client del modello è registrato con chiave <see cref="PlaygroundOptions.ConnectionStringName"/>,
    /// così non si confonde con quello del riconoscimento da foto.
    /// </summary>
    public static IServiceCollection AddPlayground(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(PlaygroundOptions.SectionName);
        services.Configure<PlaygroundOptions>(section);
        // Cache dell'inventario dei pezzi per utente (vedi PartInventory).
        services.AddMemoryCache();
        services.AddScoped<PartInventory>();
        services.AddSingleton<PlaygroundImageCache>();

        // Lavori del portale in background: uno alla volta per corsia (il modello locale usa tutta la GPU).
        services.AddSingleton<PlaygroundJobQueue>();
        services.AddHostedService<Features.Playground.RunPlaygroundJob.ConversationWorker>();
        services.AddHostedService<Features.Playground.RunPlaygroundJob.BuildWorker>();

        var options = section.Get<PlaygroundOptions>() ?? new PlaygroundOptions();

        // Motore di costruzione (servizio Python): indirizzo risolto dal service discovery di Aspire.
        services.AddHttpClient<IBuildEngine, BuildEngineClient>(client =>
                client.BaseAddress = new Uri($"https+http://{BuildEngineClient.ResourceName}"))
            .AddBuildEngineResilience(options.BuildEngineTimeout);

        switch (options.Provider)
        {
            case PlaygroundProvider.Sample:
                services.AddSingleton<IBuildDesigner, SampleBuildDesigner>();
                break;

            // Stesso formato di connection string del modello vision (Endpoint/Model/Key, /v1 aggiunto per Ollama).
            case PlaygroundProvider.Ollama or PlaygroundProvider.OpenAI
                when VisionModelConnection.TryParse(
                    configuration.GetConnectionString(PlaygroundOptions.ConnectionStringName),
                    options.Provider == PlaygroundProvider.Ollama ? RecognitionProvider.Ollama : RecognitionProvider.OpenAI,
                    out var connection):
                services.AddKeyedSingleton(
                    PlaygroundOptions.ConnectionStringName,
                    RecognitionServiceCollectionExtensions.CreateChatClient(connection, options.Timeout, TelemetrySourceName));
                services.AddSingleton<IBuildDesigner, LlmBuildDesigner>();
                break;

            default:
                services.AddSingleton<IBuildDesigner, DisabledBuildDesigner>();
                break;
        }

        return services;
    }

    /// <summary>Nome della pipeline di resilienza del client del motore di costruzione.</summary>
    internal const string BuildEngineResilienceName = "buildengine";

    /// <summary>
    /// Sostituisce la resilienza standard (10 s per tentativo, 30 s in tutto, ritenta anche dopo un timeout):
    /// una costruzione grande o in modalità Repair può durare più a lungo e ripeterla dopo un timeout
    /// moltiplicherebbe soltanto il carico sul motore. Si ritenta solo se il motore non è raggiungibile
    /// o risponde 502/503/504 (es. durante il riavvio); il timeout vale per ogni tentativo.
    /// </summary>
    internal static IHttpClientBuilder AddBuildEngineResilience(this IHttpClientBuilder builder, TimeSpan attemptTimeout)
    {
        // API "sperimentale" ma è il modo documentato per sostituire la resilienza impostata dai
        // service defaults (ConfigureHttpClientDefaults) su un singolo client.
#pragma warning disable EXTEXP0001
        builder.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
        builder.AddResilienceHandler(BuildEngineResilienceName, pipeline => pipeline
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldHandle = args => ValueTask.FromResult(IsTransient(args.Outcome))
            })
            .AddTimeout(attemptTimeout));
        return builder;
    }

    internal static bool IsTransient(Outcome<HttpResponseMessage> outcome) =>
        outcome.Exception is HttpRequestException
        || outcome.Result?.StatusCode is System.Net.HttpStatusCode.BadGateway
            or System.Net.HttpStatusCode.ServiceUnavailable
            or System.Net.HttpStatusCode.GatewayTimeout;
}
