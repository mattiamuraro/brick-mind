using BrickMind.ApiService.Infrastructure.Ai;

namespace BrickMind.ApiService.Infrastructure.Recognition;

public static class RecognitionServiceCollectionExtensions
{
    /// <summary>Sorgente OpenTelemetry delle chiamate al modello (visibili nella dashboard di Aspire).</summary>
    public const string TelemetrySourceName = "BrickMind.Recognition";

    /// <summary>
    /// Registra i riconoscitori di set e pezzi scelti con <c>Recognition:Provider</c>.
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
                services.AddSingleton<IPartRecognizer, SamplePartRecognizer>();
                break;

            case RecognitionProvider.Ollama or RecognitionProvider.OpenAI
                when ModelConnection.TryParse(
                    configuration.GetConnectionString(RecognitionOptions.ConnectionStringName),
                    options.Provider == RecognitionProvider.Ollama ? ModelServer.Ollama : ModelServer.OpenAI,
                    out var connection):
                services.AddSingleton(ChatClientFactory.Create(connection, options.Timeout, TelemetrySourceName));
                services.AddSingleton<ISetRecognizer, VisionSetRecognizer>();
                services.AddSingleton<IPartRecognizer, VisionPartRecognizer>();
                if (options.WarmUp)
                {
                    services.AddHostedService<VisionModelWarmUp>();
                }

                break;

            default:
                services.AddSingleton<ISetRecognizer, DisabledSetRecognizer>();
                services.AddSingleton<IPartRecognizer, DisabledPartRecognizer>();
                break;
        }

        return services;
    }
}
