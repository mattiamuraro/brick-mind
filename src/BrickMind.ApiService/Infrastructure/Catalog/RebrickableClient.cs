using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Client per le API v3 di Rebrickable (https://rebrickable.com/api/v3/docs/):
/// nome, anno, numero di pezzi, immagine e inventario dei pezzi.
/// </summary>
public sealed class RebrickableClient(HttpClient httpClient, IOptions<CatalogOptions> options)
{
    public static readonly Uri BaseAddress = new("https://rebrickable.com/api/v3/");

    private const int PartsPageSize = 1000;

    /// <summary>Pagine massime di un inventario (50.000 pezzi): oltre, la paginazione è considerata anomala.</summary>
    internal const int MaxPartsPages = 50;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<RebrickableSet?> GetSetAsync(string setNumber, CancellationToken cancellationToken)
    {
        using var request = CreateRequest($"lego/sets/{Uri.EscapeDataString(setNumber)}/");
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RebrickableSet>(JsonOptions, cancellationToken);
    }

    /// <summary>Set il cui nome contiene il testo, ordinati per numero di pezzi decrescente.</summary>
    public async Task<IReadOnlyList<RebrickableSet>> SearchSetsAsync(
        string text,
        int limit,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(
            $"lego/sets/?search={Uri.EscapeDataString(text)}&ordering=-num_parts&page_size={Math.Clamp(limit, 1, 100)}");
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var page = await response.Content.ReadFromJsonAsync<RebrickablePage<RebrickableSet>>(JsonOptions, cancellationToken);
        return page?.Results ?? [];
    }

    public async Task<IReadOnlyList<RebrickableInventoryPart>> GetSetPartsAsync(
        string setNumber,
        CancellationToken cancellationToken)
    {
        var parts = new List<RebrickableInventoryPart>();
        string? next = $"lego/sets/{Uri.EscapeDataString(setNumber)}/parts/?page_size={PartsPageSize}";

        for (var pages = 0; next is not null; pages++)
        {
            if (pages == MaxPartsPages)
            {
                throw new HttpRequestException($"Inventario Rebrickable oltre {MaxPartsPages} pagine.");
            }

            using var request = CreateRequest(next);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var page = await response.Content.ReadFromJsonAsync<RebrickablePage<RebrickableInventoryPart>>(
                JsonOptions, cancellationToken);

            parts.AddRange(page?.Results ?? []);
            next = page?.Next is { } link ? TrustedNextPage(link) : null;
        }

        return parts;
    }

    /// <summary>Dettaglio di un pezzo (codici sugli altri cataloghi), oppure <c>null</c> se non esiste.</summary>
    public async Task<RebrickablePartDetails?> GetPartAsync(string partNumber, CancellationToken cancellationToken)
    {
        using var request = CreateRequest($"lego/parts/{Uri.EscapeDataString(partNumber)}/");
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RebrickablePartDetails>(JsonOptions, cancellationToken);
    }

    /// <summary>Id BrickLink di ogni colore Rebrickable che ne ha uno (tutti i colori stanno in una pagina).</summary>
    public async Task<IReadOnlyDictionary<int, int>> GetBrickLinkColorIdsAsync(CancellationToken cancellationToken)
    {
        using var request = CreateRequest("lego/colors/?page_size=1000");
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var page = await response.Content.ReadFromJsonAsync<RebrickablePage<RebrickableColorDetails>>(JsonOptions, cancellationToken);
        var ids = new Dictionary<int, int>();
        foreach (var color in page?.Results ?? [])
        {
            // Le liste possono contenere null (es. per Peeron): si prende il primo id BrickLink valorizzato.
            if (color.ExternalIds?.GetValueOrDefault("BrickLink")?.ExtIds?.FirstOrDefault(id => id is not null) is { } brickLinkId)
            {
                ids[color.Id] = brickLinkId;
            }
        }

        return ids;
    }

    /// <summary>
    /// Il link alla pagina successiva arriva dalla risposta: si segue solo se resta nell'API di Rebrickable,
    /// perché la richiesta porta con sé la chiave API.
    /// </summary>
    internal static string TrustedNextPage(string link)
    {
        if (Uri.TryCreate(link, UriKind.Absolute, out var uri)
            && uri.Scheme == BaseAddress.Scheme
            && string.Equals(uri.Host, BaseAddress.Host, StringComparison.OrdinalIgnoreCase)
            && uri.Port == BaseAddress.Port
            && uri.AbsolutePath.StartsWith(BaseAddress.AbsolutePath, StringComparison.Ordinal))
        {
            return uri.AbsoluteUri;
        }

        throw new HttpRequestException("Link di paginazione Rebrickable fuori dall'API prevista.");
    }

    private HttpRequestMessage CreateRequest(string relativeOrAbsoluteUrl)
    {
        var apiKey = options.Value.RebrickableApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new CatalogNotConfiguredException(
                "Chiave API Rebrickable non configurata (Catalog:RebrickableApiKey).");
        }

        var request = new HttpRequestMessage(HttpMethod.Get, relativeOrAbsoluteUrl);
        request.Headers.TryAddWithoutValidation("Authorization", $"key {apiKey}");
        return request;
    }
}

public sealed record RebrickablePage<T>(int Count, string? Next, IReadOnlyList<T>? Results);

public sealed record RebrickableSet(
    [property: JsonPropertyName("set_num")] string SetNum,
    string Name,
    int? Year,
    int NumParts,
    string? SetImgUrl);

public sealed record RebrickableInventoryPart(
    RebrickablePart Part,
    RebrickableColor Color,
    int Quantity,
    bool IsSpare);

public sealed record RebrickablePart(string PartNum, string Name, string? PartImgUrl);

public sealed record RebrickableColor(int Id, string Name, string? Rgb);

/// <param name="ExternalIds">Codici del pezzo sugli altri cataloghi, es. <c>{"BrickLink": ["3001"]}</c>.</param>
public sealed record RebrickablePartDetails(
    string PartNum,
    string Name,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? ExternalIds);

public sealed record RebrickableColorDetails(
    int Id,
    string Name,
    IReadOnlyDictionary<string, RebrickableExternalColorIds>? ExternalIds);

public sealed record RebrickableExternalColorIds(IReadOnlyList<int?>? ExtIds);
