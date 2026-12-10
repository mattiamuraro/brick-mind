using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using OpenAI;

namespace BrickMind.ApiService.Infrastructure.Ai;

/// <summary>
/// Client dei modelli linguistici (Ollama o servizi compatibili OpenAI), condiviso dal riconoscimento
/// da foto e dal Playground.
/// </summary>
public static class ChatClientFactory
{
    /// <summary>Client per un modello con API compatibile OpenAI, con tracce OpenTelemetry.</summary>
    /// <param name="transport">Trasporto HTTP alternativo (solo per i test).</param>
    internal static IChatClient Create(
        ModelConnection connection,
        TimeSpan timeout,
        string telemetrySourceName,
        PipelineTransport? transport = null)
    {
        // Il client OpenAI usa una propria pipeline HTTP (non l'HttpClientFactory), quindi non eredita
        // i timeout brevi dello standard resilience handler: le inferenze locali possono durare decine di secondi.
        var clientOptions = new OpenAIClientOptions { Endpoint = connection.Endpoint, NetworkTimeout = timeout };
        if (transport is not null)
        {
            clientOptions.Transport = transport;
        }

        if (MaxTokensCompatibilityPolicy.IsNeededFor(connection.Endpoint))
        {
            clientOptions.AddPolicy(new MaxTokensCompatibilityPolicy(), PipelinePosition.PerCall);
        }

        var client = new OpenAIClient(new ApiKeyCredential(connection.Key ?? "unused"), clientOptions);

        return client
            .GetChatClient(connection.Model)
            .AsIChatClient()
            .AsBuilder()
            .UseOpenTelemetry(sourceName: telemetrySourceName)
            .Build();
    }
}
