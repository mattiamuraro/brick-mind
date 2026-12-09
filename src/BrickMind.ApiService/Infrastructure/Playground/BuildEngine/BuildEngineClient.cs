using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Playground.BuildEngine;

/// <summary>Client HTTP del motore di costruzione; l'indirizzo è risolto con il service discovery di Aspire.</summary>
public sealed class BuildEngineClient(HttpClient httpClient, ILogger<BuildEngineClient> logger) : IBuildEngine
{
    /// <summary>Nome della risorsa nell'AppHost (e quindi dell'host per il service discovery).</summary>
    public const string ResourceName = "buildengine";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<EngineBuildResult>> BuildAsync(EngineBuildRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync("/v1/builds", request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError(
                    "Il motore di costruzione ha risposto {StatusCode}: {Body}",
                    (int)response.StatusCode,
                    await response.Content.ReadAsStringAsync(cancellationToken));
                return BuildEngineErrors.Unavailable;
            }

            var result = await response.Content.ReadFromJsonAsync<EngineBuildResult>(JsonOptions, cancellationToken);
            return result is null ? BuildEngineErrors.Unavailable : result;
        }
        catch (Exception ex) when (IsTransport(ex, cancellationToken))
        {
            logger.LogError(ex, "Il motore di costruzione non è raggiungibile");
            return BuildEngineErrors.Unavailable;
        }
    }

    public async Task<Result<string>> RenderAsync(EngineRenderRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync("/v1/render", request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Il motore di costruzione ha risposto {StatusCode} al render", (int)response.StatusCode);
                return BuildEngineErrors.Unavailable;
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (Exception ex) when (IsTransport(ex, cancellationToken))
        {
            logger.LogError(ex, "Il motore di costruzione non è raggiungibile");
            return BuildEngineErrors.Unavailable;
        }
    }

    public async Task<Result<string>> PreviewAsync(EngineBuildRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync("/v1/preview", request, JsonOptions, cancellationToken);
            if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
            {
                return BuildEngineErrors.NothingToPreview;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Il motore di costruzione ha risposto {StatusCode} all'anteprima", (int)response.StatusCode);
                return BuildEngineErrors.Unavailable;
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (Exception ex) when (IsTransport(ex, cancellationToken))
        {
            logger.LogError(ex, "Il motore di costruzione non è raggiungibile");
            return BuildEngineErrors.Unavailable;
        }
    }

    /// <summary>Errori di rete, timeout (anche della pipeline di resilienza) e risposte illeggibili; non l'annullamento.</summary>
    private static bool IsTransport(Exception ex, CancellationToken cancellationToken) =>
        ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested;
}
