using BrickMind.ApiService.Infrastructure.Catalog;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.TestDoubles;

/// <summary>Costruisce i client dei cataloghi esterni sopra uno <see cref="StubHttpMessageHandler"/>.</summary>
public static class CatalogClients
{
    public const string RebrickableKey = "rb-key";
    public const string BricksetKey = "bs key&x";

    public static IOptions<CatalogOptions> Options(string? rebrickableKey = RebrickableKey, string? bricksetKey = BricksetKey) =>
        Microsoft.Extensions.Options.Options.Create(new CatalogOptions
        {
            RebrickableApiKey = rebrickableKey,
            BricksetApiKey = bricksetKey
        });

    public static RebrickableClient Rebrickable(StubHttpMessageHandler handler, IOptions<CatalogOptions>? options = null) =>
        new(new HttpClient(handler) { BaseAddress = RebrickableClient.BaseAddress }, options ?? Options());

    public static BricksetClient Brickset(StubHttpMessageHandler handler, IOptions<CatalogOptions>? options = null) =>
        new(new HttpClient(handler) { BaseAddress = BricksetClient.BaseAddress }, options ?? Options());
}
