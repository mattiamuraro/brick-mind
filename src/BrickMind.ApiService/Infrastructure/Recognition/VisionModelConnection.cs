using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>
/// Connection string del modello vision, nel formato usato dalle integrazioni Aspire:
/// <c>Endpoint=http://localhost:11434;Model=qwen3-vl:4b-instruct</c> oppure
/// <c>Endpoint=https://api.openai.com/v1;Model=gpt-…;Key=sk-…</c>.
/// </summary>
public sealed record VisionModelConnection(Uri Endpoint, string Model, string? Key)
{
    public static bool TryParse(
        string? connectionString,
        RecognitionProvider provider,
        [NotNullWhen(true)] out VisionModelConnection? connection)
    {
        connection = null;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var endpoint = Get(builder, "Endpoint");
        var model = Get(builder, "Model") ?? Get(builder, "Deployment");
        var key = Get(builder, "Key") ?? Get(builder, "ApiKey") ?? Get(builder, "AccessKey");

        if (string.IsNullOrWhiteSpace(model))
        {
            return false;
        }

        // Senza endpoint con il provider OpenAI si usa il servizio ufficiale.
        endpoint ??= provider == RecognitionProvider.OpenAI ? "https://api.openai.com/v1" : null;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            return false;
        }

        // Ollama espone l'API compatibile OpenAI sotto /v1.
        if (provider == RecognitionProvider.Ollama && !uri.AbsolutePath.TrimEnd('/').EndsWith("/v1", StringComparison.Ordinal))
        {
            uri = new Uri(uri, uri.AbsolutePath.TrimEnd('/') + "/v1");
        }

        connection = new VisionModelConnection(uri, model, key);
        return true;
    }

    private static string? Get(DbConnectionStringBuilder builder, string key) =>
        builder.TryGetValue(key, out var value) && value is string s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
}
