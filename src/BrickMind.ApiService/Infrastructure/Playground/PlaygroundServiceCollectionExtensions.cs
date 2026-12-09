using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Infrastructure.Recognition;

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
        services.AddScoped<PartInventory>();

        // Lavori del portale in background: uno alla volta per corsia (il modello locale usa tutta la GPU).
        services.AddSingleton<PlaygroundJobQueue>();
        services.AddHostedService<Features.Playground.RunPlaygroundJob.ConversationWorker>();
        services.AddHostedService<Features.Playground.RunPlaygroundJob.BuildWorker>();

        // Motore di costruzione (servizio Python): indirizzo risolto dal service discovery di Aspire.
        services.AddHttpClient<IBuildEngine, BuildEngineClient>(client =>
            client.BaseAddress = new Uri($"https+http://{BuildEngineClient.ResourceName}"));

        var options = section.Get<PlaygroundOptions>() ?? new PlaygroundOptions();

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
}
