using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace BrickMind.ApiService.Infrastructure.Ai;

/// <summary>Tipo di server che espone il modello (entrambi con API compatibile OpenAI).</summary>
public enum ModelServer
{
    /// <summary>Ollama: l'API compatibile OpenAI è sotto <c>/v1</c>, aggiunto all'endpoint se manca.</summary>
    Ollama,

    /// <summary>OpenAI o servizio compatibile: senza endpoint si usa il servizio ufficiale.</summary>
    OpenAI
}

/// <summary>
/// Connection string di un modello linguistico (riconoscimento da foto e Playground), nel formato usato
/// dalle integrazioni Aspire:
/// <c>Endpoint=http://localhost:11434;Model=qwen3-vl:4b-instruct</c> oppure
/// <c>Endpoint=https://api.openai.com/v1;Model=gpt-…;Key=sk-…</c>.
/// </summary>
public sealed record ModelConnection(Uri Endpoint, string Model, string? Key)
{
    public static bool TryParse(
        string? connectionString,
        ModelServer server,
        [NotNullWhen(true)] out ModelConnection? connection)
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

        // Senza endpoint con il server OpenAI si usa il servizio ufficiale.
        endpoint ??= server == ModelServer.OpenAI ? "https://api.openai.com/v1" : null;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            return false;
        }

        // Ollama espone l'API compatibile OpenAI sotto /v1.
        if (server == ModelServer.Ollama && !uri.AbsolutePath.TrimEnd('/').EndsWith("/v1", StringComparison.Ordinal))
        {
            uri = new Uri(uri, uri.AbsolutePath.TrimEnd('/') + "/v1");
        }

        connection = new ModelConnection(uri, model, key);
        return true;
    }

    private static string? Get(DbConnectionStringBuilder builder, string key) =>
        builder.TryGetValue(key, out var value) && value is string s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
}
