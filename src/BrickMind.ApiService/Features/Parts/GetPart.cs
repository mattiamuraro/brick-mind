using BrickMind.ApiService.Domain.Parts;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>
/// Scheda di un pezzo: dati del catalogo, peso e misure, i colori in cui esiste (con anni, stato di produzione,
/// codici elemento e probabile disponibilità sugli store ufficiali) e quanti pezzi possiede l'utente per colore.
/// </summary>
public static class GetPart
{
    public sealed record Query(Guid UserId, string PartNumber);

    /// <param name="InSets">Pezzi contenuti nei set della collezione (per il numero di copie).</param>
    /// <param name="Loose">Pezzi sfusi registrati a mano.</param>
    public sealed record Owned(long InSets, long Loose, long Total);

    /// <param name="ColorId">Id del colore nel catalogo; <c>null</c> per un colore presente solo nei set dell'utente.</param>
    /// <param name="OfficialStore">Vedi <see cref="OfficialStoreAvailability"/>.</param>
    /// <param name="OfficialStoreUrl">Ricerca del codice elemento su LEGO Pick a Brick.</param>
    /// <param name="MarketUrl">Offerte del pezzo, in questo colore, su BrickLink.</param>
    /// <param name="HasMarketData"><c>true</c> se si può chiedere la disponibilità sul mercato per questo colore.</param>
    public sealed record ColorItem(
        int? ColorId,
        string Name,
        string? Rgb,
        bool IsTransparent,
        int? YearFrom,
        int? YearTo,
        int SetCount,
        string Status,
        string? ImageUrl,
        IReadOnlyList<string> ElementIds,
        string OfficialStore,
        string? OfficialStoreUrl,
        string? MarketUrl,
        bool HasMarketData,
        Owned Owned);

    public sealed record Links(string Rebrickable, string BrickLink);

    /// <param name="Physical">Peso e ingombro; <c>null</c> se non noti né stimabili.</param>
    /// <param name="MarketConfigured"><c>true</c> se la disponibilità sul mercato (BrickLink) è configurata.</param>
    public sealed record Response(
        string PartNumber,
        string Name,
        int? CategoryId,
        string? CategoryName,
        string? Material,
        string? ImageUrl,
        int? YearFrom,
        int? YearTo,
        int SetCount,
        string Status,
        PartPhysicalData? Physical,
        Owned Owned,
        IReadOnlyList<ColorItem> Colors,
        Links Links,
        bool MarketConfigured,
        int InProductionSinceYear);

    public sealed class Handler(
        AppDbContext dbContext,
        PartPhysicalDataStore physicalData,
        IPartMarketSource market,
        IOptions<PartsCatalogOptions> options,
        TimeProvider timeProvider)
    {
        public async Task<Result<Response>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            if (!PartNumbers.IsValid(query.PartNumber))
            {
                return PartErrors.NotFound(query.PartNumber);
            }

            // Tracciato: i dati fisici letti dalla sorgente esterna vengono salvati sul pezzo.
            var part = await dbContext.CatalogParts
                .Include(p => p.Category)
                .SingleOrDefaultAsync(p => p.PartNumber == query.PartNumber, cancellationToken);
            if (part is null)
            {
                return PartErrors.NotFound(query.PartNumber);
            }

            var minYear = PartStatuses.MinProductionYear(timeProvider.GetUtcNow(), options.Value);
            var physical = await physicalData.GetAsync(part, cancellationToken);

            var catalogColors = await dbContext.CatalogPartColors
                .AsNoTracking()
                .Where(c => c.PartNumber == part.PartNumber)
                .Select(c => new
                {
                    c.ColorId,
                    c.Color!.Name,
                    c.Color.Rgb,
                    c.Color.IsTransparent,
                    c.Color.BrickLinkId,
                    c.YearFrom,
                    c.YearTo,
                    c.SetCount,
                    c.ImageUrl,
                    c.ElementIds
                })
                .ToListAsync(cancellationToken);

            // Raggruppati di nuovo senza distinzione di maiuscole: non tutti i database confrontano i nomi così.
            var inSets = (await PartOwnership.InSetsByColorAsync(dbContext, query.UserId, part.PartNumber, cancellationToken))
                .GroupBy(q => q.ColorName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Sum(q => q.Quantity), StringComparer.OrdinalIgnoreCase);
            var loose = (await PartOwnership.LooseByColorAsync(dbContext, query.UserId, part.PartNumber, cancellationToken))
                .ToDictionary(q => q.ColorId, q => q.Quantity);

            var brickLinkNumber = part.BrickLinkNumber ?? part.PartNumber;
            var colors = catalogColors
                .Select(c =>
                {
                    var status = PartStatuses.Of(c.YearTo, minYear);
                    var elementIds = c.ElementIds.Split(',', StringSplitOptions.RemoveEmptyEntries);
                    var setQuantity = inSets.GetValueOrDefault(c.Name);
                    var looseQuantity = loose.GetValueOrDefault(c.ColorId);
                    return new ColorItem(
                        c.ColorId,
                        c.Name,
                        c.Rgb,
                        c.IsTransparent,
                        c.YearFrom,
                        c.YearTo,
                        c.SetCount,
                        status,
                        c.ImageUrl,
                        elementIds,
                        OfficialStoreAvailability.Of(status, elementIds),
                        elementIds.Length > 0 ? PartLinks.PickABrick(elementIds[0]) : null,
                        c.BrickLinkId is { } blColor ? PartLinks.BrickLink(brickLinkNumber, blColor) : null,
                        market.IsAvailable && c.BrickLinkId is not null,
                        new Owned(setQuantity, looseQuantity, setQuantity + looseQuantity));
                })
                .ToList();

            // Colori dei set dell'utente assenti dal catalogo del pezzo (catalogo non ancora aggiornato).
            var known = colors.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            colors.AddRange(inSets
                .Where(e => !known.Contains(e.Key))
                .Select(e => new ColorItem(
                    null, e.Key, null, false, null, null, 0, PartStatuses.Unknown, null, [],
                    OfficialStoreAvailability.Unknown, null, null, false, new Owned(e.Value, 0, e.Value))));

            var ordered = colors
                .OrderByDescending(c => c.Owned.Total)
                .ThenByDescending(c => c.SetCount)
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var totalInSets = ordered.Sum(c => c.Owned.InSets);
            var totalLoose = ordered.Sum(c => c.Owned.Loose);

            return new Response(
                part.PartNumber,
                part.Name,
                part.CategoryId,
                part.Category?.Name,
                part.Material,
                part.ImageUrl,
                part.YearFrom,
                part.YearTo,
                part.SetCount,
                PartStatuses.Of(part.YearTo, minYear),
                physical,
                new Owned(totalInSets, totalLoose, totalInSets + totalLoose),
                ordered,
                new Links(PartLinks.Rebrickable(part.PartNumber), PartLinks.BrickLink(brickLinkNumber)),
                market.IsAvailable,
                minYear);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("parts/{partNumber}", async (string partNumber, CurrentUser user, Handler handler, CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(new Query(user.Id, partNumber), ct);

                    return result.ToHttpResult(value => Results.Ok(value));
                })
                .RequireAuthorization()
                .WithName("GetPart")
                .WithTags("Parts")
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
