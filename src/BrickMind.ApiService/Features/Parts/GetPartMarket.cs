using BrickMind.ApiService.Domain.Parts;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>
/// Disponibilità di un pezzo, in un colore, sul mercato non ufficiale (offerte attive dei venditori BrickLink).
/// Separata dalla scheda del pezzo perché interroga un servizio esterno con quote d'uso: la scheda resta veloce.
/// </summary>
public static class GetPartMarket
{
    public sealed record Query(string PartNumber, int ColorId);

    /// <param name="Configured"><c>false</c> se la sorgente non è configurata (credenziali BrickLink assenti).</param>
    /// <param name="Availability">Offerte attive; <c>null</c> se nessuna o non configurata.</param>
    public sealed record Response(
        string PartNumber,
        int ColorId,
        bool Configured,
        PartMarketAvailability? Availability,
        string? Url);

    public sealed class Handler(AppDbContext dbContext, IPartMarketSource market, ILogger<Handler> logger)
    {
        public async Task<Result<Response>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            if (!PartNumbers.IsValid(query.PartNumber))
            {
                return PartErrors.NotFound(query.PartNumber);
            }

            var color = await dbContext.CatalogPartColors
                .AsNoTracking()
                .Where(c => c.PartNumber == query.PartNumber && c.ColorId == query.ColorId)
                .Select(c => new
                {
                    BrickLinkNumber = dbContext.CatalogParts
                        .Where(p => p.PartNumber == c.PartNumber)
                        .Select(p => p.BrickLinkNumber ?? p.PartNumber)
                        .First(),
                    c.Color!.BrickLinkId
                })
                .SingleOrDefaultAsync(cancellationToken);
            if (color is null)
            {
                return PartErrors.ColorNotFound(query.PartNumber, query.ColorId);
            }

            if (!market.IsAvailable || color.BrickLinkId is not { } brickLinkColor)
            {
                return new Response(query.PartNumber, query.ColorId, market.IsAvailable, null, null);
            }

            try
            {
                var availability = await market.GetAsync(color.BrickLinkNumber, brickLinkColor, cancellationToken);
                return new Response(
                    query.PartNumber,
                    query.ColorId,
                    true,
                    availability,
                    PartLinks.BrickLink(color.BrickLinkNumber, brickLinkColor));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Disponibilità sul mercato del pezzo {PartNumber} non determinata", query.PartNumber);
                return PartErrors.MarketUnavailable;
            }
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("parts/{partNumber}/colors/{colorId:int}/market", async (
                    string partNumber,
                    int colorId,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(new Query(partNumber, colorId), ct);

                    return result.ToHttpResult(value => Results.Ok(value));
                })
                .RequireAuthorization()
                .RequireRateLimiting(RateLimitPolicies.Catalog)
                .WithName("GetPartMarket")
                .WithTags("Parts")
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
