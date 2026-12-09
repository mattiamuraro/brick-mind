using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Client per le API v3 di Brickset (https://brickset.com/article/52664/api-version-3-documentation):
/// disponibilità in commercio e foto aggiuntive. È opzionale: senza chiave non viene interrogato.
/// </summary>
public sealed class BricksetClient(HttpClient httpClient, IOptions<CatalogOptions> options)
{
    public static readonly Uri BaseAddress = new("https://brickset.com/api/v3.asmx/");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.BricksetApiKey);

    public async Task<BricksetSet?> GetSetAsync(string setNumber, CancellationToken cancellationToken)
    {
        var parameters = JsonSerializer.Serialize(new { setNumber });
        var response = await GetAsync<BricksetSetsResponse>(
            $"getSets?apiKey={ApiKey}&userHash=&params={Uri.EscapeDataString(parameters)}",
            cancellationToken);

        return response.Sets?.FirstOrDefault();
    }

    public async Task<IReadOnlyList<BricksetImage>> GetAdditionalImagesAsync(int setId, CancellationToken cancellationToken)
    {
        var response = await GetAsync<BricksetImagesResponse>(
            $"getAdditionalImages?apiKey={ApiKey}&setID={setId}",
            cancellationToken);

        return response.AdditionalImages ?? [];
    }

    private string ApiKey => Uri.EscapeDataString(options.Value.BricksetApiKey ?? string.Empty);

    private async Task<T> GetAsync<T>(string url, CancellationToken cancellationToken)
        where T : BricksetResponse
    {
        var response = await httpClient.GetFromJsonAsync<T>(url, JsonOptions, cancellationToken)
            ?? throw new HttpRequestException("Risposta vuota da Brickset.");

        // Brickset risponde 200 anche in caso di errore, con status = "error".
        if (!string.Equals(response.Status, "success", StringComparison.OrdinalIgnoreCase))
        {
            throw new HttpRequestException($"Errore Brickset: {response.Message}");
        }

        return response;
    }
}

public abstract record BricksetResponse
{
    public string? Status { get; init; }

    public string? Message { get; init; }
}

public sealed record BricksetSetsResponse : BricksetResponse
{
    public IReadOnlyList<BricksetSet>? Sets { get; init; }
}

public sealed record BricksetImagesResponse : BricksetResponse
{
    public IReadOnlyList<BricksetImage>? AdditionalImages { get; init; }
}

public sealed record BricksetSet
{
    [JsonPropertyName("setID")]
    public int SetId { get; init; }

    public string? Name { get; init; }

    public int? Pieces { get; init; }

    public BricksetImage? Image { get; init; }

    public string? Availability { get; init; }

    public DateTime? LaunchDate { get; init; }

    public DateTime? ExitDate { get; init; }

    [JsonPropertyName("LEGOCom")]
    public Dictionary<string, BricksetRegionInfo>? LegoCom { get; init; }
}

public sealed record BricksetImage
{
    [JsonPropertyName("thumbnailURL")]
    public string? ThumbnailUrl { get; init; }

    [JsonPropertyName("imageURL")]
    public string? ImageUrl { get; init; }
}

public sealed record BricksetRegionInfo
{
    /// <summary>Prezzo di listino su LEGO.com nella valuta della regione (US: USD, UK: GBP, CA: CAD, DE: EUR).</summary>
    public decimal? RetailPrice { get; init; }

    public DateTime? DateFirstAvailable { get; init; }

    public DateTime? DateLastAvailable { get; init; }
}
