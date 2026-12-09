using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text.Json.Nodes;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>
/// Il client OpenAI indica il limite della risposta con <c>max_completion_tokens</c>, che Ollama e altri server
/// compatibili ignorano: rispettano solo il vecchio <c>max_tokens</c>. Senza limite un modello locale che gira a
/// vuoto (succede con le risposte JSON vincolate) genera fino a riempire il contesto e la richiesta scade dopo
/// minuti. Questa policy aggiunge <c>max_tokens</c> con lo stesso valore; non va usata con l'API di OpenAI, che
/// per alcuni modelli rifiuta il vecchio parametro.
/// </summary>
internal sealed class MaxTokensCompatibilityPolicy : PipelinePolicy
{
    private const string MaxCompletionTokens = "max_completion_tokens";
    private const string MaxTokens = "max_tokens";

    public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
    {
        AddMaxTokens(message);
        ProcessNext(message, pipeline, currentIndex);
    }

    public override ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int currentIndex)
    {
        AddMaxTokens(message);
        return ProcessNextAsync(message, pipeline, currentIndex);
    }

    internal static void AddMaxTokens(PipelineMessage message)
    {
        if (message.Request.Content is not { } content)
        {
            return;
        }

        using var buffer = new MemoryStream();
        content.WriteTo(buffer);
        if (!TryAddMaxTokens(buffer.ToArray(), out var updated))
        {
            return;
        }

        message.Request.Content = BinaryContent.Create(BinaryData.FromString(updated));
    }

    /// <summary>Il corpo con <c>max_tokens</c> aggiunto, se c'è <c>max_completion_tokens</c> e manca l'altro.</summary>
    internal static bool TryAddMaxTokens(byte[] body, out string updated)
    {
        updated = "";
        JsonObject? json;
        try
        {
            json = JsonNode.Parse(body) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }

        if (json is null || json.ContainsKey(MaxTokens) || json[MaxCompletionTokens] is not JsonValue limit)
        {
            return false;
        }

        json[MaxTokens] = limit.DeepClone();
        updated = json.ToJsonString();
        return true;
    }

    /// <summary>L'API ufficiale di OpenAI conosce <c>max_completion_tokens</c>: lì la policy non serve.</summary>
    internal static bool IsNeededFor(Uri? endpoint) =>
        endpoint is not null && !endpoint.Host.EndsWith("openai.com", StringComparison.OrdinalIgnoreCase);
}
