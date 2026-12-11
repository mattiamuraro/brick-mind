using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Client per le API di BrickLink (https://www.bricklink.com/v3/api/price_guide_detail.page):
/// la "price guide" riassume le vendite tra collezionisti degli ultimi sei mesi.
/// È opzionale: senza credenziali OAuth non viene interrogato.
/// </summary>
public sealed class BrickLinkClient(HttpClient httpClient, IOptions<CatalogOptions> options, TimeProvider timeProvider)
{
    public static readonly Uri BaseAddress = new("https://api.bricklink.com/api/store/v1/");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public bool IsConfigured => options.Value.BrickLink.IsConfigured;

    /// <summary>
    /// Media delle vendite concluse negli ultimi sei mesi per un set nuovo (<paramref name="isNew"/>) o usato,
    /// oppure <c>null</c> se BrickLink non conosce il set.
    /// </summary>
    public Task<BrickLinkPriceGuide?> GetSoldPriceGuideAsync(
        string setNumber,
        bool isNew,
        string currencyCode,
        CancellationToken cancellationToken) =>
        GetAsync<BrickLinkPriceGuide>(
            $"items/SET/{Uri.EscapeDataString(setNumber)}/price" +
            $"?guide_type=sold&new_or_used={(isNew ? "N" : "U")}&currency_code={Uri.EscapeDataString(currencyCode)}",
            cancellationToken);

    /// <summary>
    /// Offerte attualmente in vendita (guida "stock") di un pezzo in un colore BrickLink, nuovo o usato;
    /// <c>null</c> se BrickLink non conosce il pezzo.
    /// </summary>
    public Task<BrickLinkPriceGuide?> GetPartStockGuideAsync(
        string partNumber,
        int colorId,
        bool isNew,
        string currencyCode,
        CancellationToken cancellationToken) =>
        GetAsync<BrickLinkPriceGuide>(
            $"items/PART/{Uri.EscapeDataString(partNumber)}/price" +
            $"?guide_type=stock&new_or_used={(isNew ? "N" : "U")}&color_id={colorId}" +
            $"&currency_code={Uri.EscapeDataString(currencyCode)}",
            cancellationToken);

    /// <summary>Scheda del catalogo di un pezzo (peso e ingombro), oppure <c>null</c> se non esiste.</summary>
    public Task<BrickLinkCatalogItem?> GetPartAsync(string partNumber, CancellationToken cancellationToken) =>
        GetAsync<BrickLinkCatalogItem>($"items/PART/{Uri.EscapeDataString(partNumber)}", cancellationToken);

    private async Task<T?> GetAsync<T>(string relativeUrl, CancellationToken cancellationToken)
        where T : class
    {
        var url = new Uri(BaseAddress, relativeUrl);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Authorization", "OAuth " + Sign(request.Method, url));

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<BrickLinkResponse<T>>(JsonOptions, cancellationToken)
            ?? throw new HttpRequestException("Risposta vuota da BrickLink.");

        // BrickLink risponde 200 anche in caso di errore: il codice reale è in meta.code.
        return body.Meta?.Code switch
        {
            200 => body.Data,
            404 => null,
            _ => throw new HttpRequestException($"Errore BrickLink {body.Meta?.Code}: {body.Meta?.Description} {body.Meta?.Message}")
        };
    }

    private string Sign(HttpMethod method, Uri url)
    {
        var credentials = options.Value.BrickLink;
        if (!credentials.IsConfigured)
        {
            throw new CatalogNotConfiguredException(
                "Credenziali BrickLink non configurate (Catalog:BrickLink:ConsumerKey, ConsumerSecret, TokenValue, TokenSecret).");
        }

        return OAuth1Signer.CreateAuthorizationParameter(
            method,
            url,
            new OAuth1Signer.Credentials(
                credentials.ConsumerKey!,
                credentials.ConsumerSecret!,
                credentials.TokenValue!,
                credentials.TokenSecret!),
            timeProvider.GetUtcNow().ToUnixTimeSeconds(),
            Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
    }
}

public sealed record BrickLinkResponse<T>(BrickLinkMeta? Meta, T? Data);

public sealed record BrickLinkMeta(int Code, string? Message, string? Description);

/// <param name="AvgPrice">Prezzo medio per lotto venduto.</param>
/// <param name="QtyAvgPrice">Prezzo medio ponderato sulle quantità vendute.</param>
/// <param name="UnitQuantity">Numero di vendite (lotti).</param>
/// <param name="TotalQuantity">Numero di pezzi venduti.</param>
public sealed record BrickLinkPriceGuide(
    string? NewOrUsed,
    string? CurrencyCode,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? AvgPrice,
    decimal? QtyAvgPrice,
    int UnitQuantity,
    int TotalQuantity);

/// <param name="Weight">Peso in grammi, es. <c>"2.32"</c>.</param>
/// <param name="DimX">Ingombro in stud, es. <c>"4"</c>.</param>
/// <param name="DimY">Ingombro in stud, es. <c>"2"</c>.</param>
/// <param name="DimZ">Altezza in mattoncini, anche frazionaria, es. <c>"1/3"</c>.</param>
public sealed record BrickLinkCatalogItem(
    string? No,
    string? Name,
    string? Weight,
    string? DimX,
    string? DimY,
    string? DimZ,
    bool IsObsolete);
