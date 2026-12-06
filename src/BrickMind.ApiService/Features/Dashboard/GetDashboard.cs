using System.Security.Claims;
using BrickMind.ApiService.Domain.Users;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Dashboard;

/// <summary>
/// Dati della home/dashboard: benvenuto e statistiche sui pezzi della collezione.
/// </summary>
public static class GetDashboard
{
    public const int TopPartsCount = 5;

    public sealed record Query(Guid UserId);

    public sealed record Response(string DisplayName, DateTime MemberSinceUtc, PartStats Parts);

    /// <param name="Total">Somma dei pezzi ufficiali dei set registrati, moltiplicati per le copie possedute.</param>
    /// <param name="Top">I pezzi (forma + colore) più presenti, ricambi esclusi.</param>
    /// <param name="EstimatedWeightGrams">Peso stimato di tutti i pezzi.</param>
    /// <param name="EstimatedStackHeightMeters">Altezza stimata impilando tutti i pezzi uno sopra l'altro.</param>
    /// <param name="EstimatedValueEur">
    /// Valore stimato di tutti i pezzi come se fossero comprati sfusi a prezzo di listino LEGO (Pick a Brick),
    /// indipendentemente dal prezzo dei set.
    /// </param>
    public sealed record PartStats(
        long Total,
        IReadOnlyList<TopPart> Top,
        double EstimatedWeightGrams,
        double EstimatedStackHeightMeters,
        decimal EstimatedValueEur);

    public sealed record TopPart(
        string PartNumber,
        string Name,
        string ColorName,
        string? ColorRgb,
        string? ImageUrl,
        long Quantity);

    public sealed class Handler(AppDbContext dbContext)
    {
        public async Task<Result<Response>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            var user = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == query.UserId)
                .Select(u => new { u.DisplayName, u.CreatedAtUtc })
                .SingleOrDefaultAsync(cancellationToken);

            if (user is null)
            {
                return UserErrors.NotFound;
            }

            var parts = await GetPartStatsAsync(query.UserId, cancellationToken);
            return new Response(user.DisplayName, user.CreatedAtUtc, parts);
        }

        private async Task<PartStats> GetPartStatsAsync(Guid userId, CancellationToken cancellationToken)
        {
            var userSets = dbContext.UserSets.Where(us => us.UserId == userId);

            var total = await userSets.SumAsync(us => (long)us.Quantity * us.Set!.NumParts, cancellationToken);

            // Inventario aggregato sul database: una riga per pezzo+colore.
            var inventory = await (
                    from us in userSets
                    join p in dbContext.Set<CatalogSetPart>() on us.SetNumber equals p.SetNumber
                    where !p.IsSpare
                    group new { p, us.Quantity } by new { p.PartNumber, p.ColorName } into g
                    select new
                    {
                        g.Key.PartNumber,
                        g.Key.ColorName,
                        Name = g.Max(x => x.p.Name),
                        ColorRgb = g.Max(x => x.p.ColorRgb),
                        ImageUrl = g.Max(x => x.p.ImageUrl),
                        Quantity = g.Sum(x => (long)x.p.Quantity * x.Quantity)
                    })
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var top = inventory
                .OrderByDescending(i => i.Quantity)
                .ThenBy(i => i.PartNumber, StringComparer.Ordinal)
                .ThenBy(i => i.ColorName, StringComparer.Ordinal)
                .Take(TopPartsCount)
                .Select(i => new TopPart(i.PartNumber, i.Name, i.ColorName, i.ColorRgb, i.ImageUrl, i.Quantity))
                .ToList();

            double weightGrams = 0;
            double heightMm = 0;
            decimal valueEur = 0;
            foreach (var item in inventory)
            {
                var estimate = PartEstimates.For(item.Name);
                weightGrams += estimate.WeightGrams * item.Quantity;
                heightMm += estimate.HeightMm * item.Quantity;
                valueEur += estimate.PriceEur * item.Quantity;
            }

            // Set senza inventario (o con inventario incompleto): stima con i valori medi.
            var notInventoried = Math.Max(0, total - inventory.Sum(i => i.Quantity));
            weightGrams += PartEstimates.DefaultWeightGrams * notInventoried;
            heightMm += PartEstimates.DefaultHeightMm * notInventoried;
            valueEur += PartEstimates.DefaultPriceEur * notInventoried;

            return new PartStats(
                total,
                top,
                Math.Round(weightGrams, 1),
                Math.Round(heightMm / 1000, 2),
                Math.Round(valueEur, 2));
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("dashboard", async (ClaimsPrincipal principal, Handler handler, CancellationToken ct) =>
                {
                    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(new Query(userId), ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("GetDashboard")
                .WithTags("Dashboard")
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status401Unauthorized);
        }
    }
}
