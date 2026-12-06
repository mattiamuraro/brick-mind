using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;

namespace BrickMind.ApiService.Infrastructure.Recognition;

public static class RecognitionServiceCollectionExtensions
{
    /// <summary>Sorgente OpenTelemetry delle chiamate al modello (visibili nella dashboard di Aspire).</summary>
    public const string TelemetrySourceName = "BrickMind.Recognition";

    /// <summary>
    /// Registra il riconoscitore di set scelto con <c>Recognition:Provider</c>.
    /// Ollama e OpenAI condividono lo stesso client (API compatibile OpenAI): cambiare modello o
    /// fornitore richiede solo di modificare la connection string <c>vision</c>.
    /// </summary>
    public static IServiceCollection AddSetRecognition(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(RecognitionOptions.SectionName);
        services.Configure<RecognitionOptions>(section);

        var options = section.Get<RecognitionOptions>() ?? new RecognitionOptions();

        switch (options.Provider)
        {
            case RecognitionProvider.Sample:
                services.AddSingleton<ISetRecognizer, SampleSetRecognizer>();
                break;

            case RecognitionProvider.Ollama or RecognitionProvider.OpenAI
                when VisionModelConnection.TryParse(
                    configuration.GetConnectionString(RecognitionOptions.ConnectionStringName),
                    options.Provider,
                    out var connection):
                services.AddSingleton(CreateChatClient(connection, options.Timeout));
                services.AddSingleton<ISetRecognizer, VisionSetRecognizer>();
                if (options.WarmUp)
                {
                    services.AddHostedService<VisionModelWarmUp>();
                }

                break;

            default:
                services.AddSingleton<ISetRecognizer, DisabledSetRecognizer>();
                break;
        }

        return services;
    }

    private static IChatClient CreateChatClient(VisionModelConnection connection, TimeSpan timeout)
    {
        // Il client OpenAI usa una propria pipeline HTTP (non l'HttpClientFactory), quindi non eredita
        // i timeout brevi dello standard resilience handler: le inferenze locali possono durare decine di secondi.
        var client = new OpenAIClient(
            new ApiKeyCredential(connection.Key ?? "unused"),
            new OpenAIClientOptions { Endpoint = connection.Endpoint, NetworkTimeout = timeout });

        return client
            .GetChatClient(connection.Model)
            .AsIChatClient()
            .AsBuilder()
            .UseOpenTelemetry(sourceName: TelemetrySourceName)
            .Build();
    }
}
