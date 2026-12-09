using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Features.Dashboard;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Features.Catalog;

/// <summary>
/// Confronta tre prezzi di un set: il listino ufficiale LEGO, il prezzo medio sul mercato dei collezionisti
/// (utile soprattutto per i set ritirati) e quanto costerebbe comprare tutti i pezzi sfusi.
/// Usato dalla scheda del set sia in registrazione sia per i set già in collezione.
/// </summary>
public static class GetSetPriceComparison
{
    public const string LoosePartsCurrency = "EUR";

    public sealed record Query(string SetNumber);

    /// <param name="Amount">Costo stimato di tutti i pezzi (esclusi i ricambi) comprati sfusi.</param>
    /// <param name="PartCount">Pezzi considerati.</param>
    /// <param name="EstimatedPartCount">Pezzi di forma non riconosciuta o fuori inventario, stimati al prezzo medio.</param>
    public sealed record LoosePartsPrice(
        decimal Amount,
        string Currency,
        int PartCount,
        int EstimatedPartCount,
        string Source);

    /// <param name="Retail">Listino ufficiale LEGO; <c>null</c> se non disponibile.</param>
    /// <param name="Collector">Prezzo medio tra collezionisti; <c>null</c> se non disponibile.</param>
    public sealed record Response(
        string SetNumber,
        RetailPrice? Retail,
        CollectorPrice? Collector,
        LoosePartsPrice LooseParts);

    public sealed class Handler(CatalogSetStore store, ISetPriceSource prices)
    {
        public async Task<Result<Response>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            if (!SetNumber.TryNormalize(query.SetNumber, out var setNumber))
            {
                return SetErrors.InvalidSetNumber;
            }

            var catalogResult = await store.GetOrSynchronizeAsync(setNumber, forceRefresh: false, cancellationToken);
            if (catalogResult.IsFailure)
            {
                return catalogResult.Error;
            }

            var set = catalogResult.Value;
            var market = await prices.GetPricesAsync(set.SetNumber, cancellationToken);

            return new Response(set.SetNumber, market.Retail, market.Collector, EstimateLooseParts(set));
        }

        internal static LoosePartsPrice EstimateLooseParts(CatalogSet set)
        {
            decimal amount = 0;
            var inventoried = 0;
            var estimated = 0;

            foreach (var part in set.Parts.Where(p => !p.IsSpare))
            {
                amount += PartEstimates.For(part.Name).PriceEur * part.Quantity;
                inventoried += part.Quantity;
                if (!PartEstimates.IsRecognized(part.Name))
                {
                    estimated += part.Quantity;
                }
            }

            // Inventario assente o incompleto: i pezzi mancanti sono stimati con il prezzo medio.
            var notInventoried = Math.Max(0, set.NumParts - inventoried);
            amount += PartEstimates.DefaultPriceEur * notInventoried;

            return new LoosePartsPrice(
                Math.Round(amount, 2),
                LoosePartsCurrency,
                inventoried + notInventoried,
                estimated + notInventoried,
                "Stima su listino LEGO Pick a Brick");
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("catalog/sets/{setNumber}/prices", async (string setNumber, Handler handler, CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(new Query(setNumber), ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("GetSetPriceComparison")
                .WithTags("Catalog")
                .Produces<Response>()
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
