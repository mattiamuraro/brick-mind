using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Features.Catalog;

/// <summary>
/// Cerca un set nel catalogo a partire dal numero (es. <c>75192</c>) e ne restituisce nome, foto,
/// numero di pezzi, inventario e disponibilità. Usato dal form di registrazione per l'anteprima.
/// </summary>
public static class LookupCatalogSet
{
    public sealed record Query(string SetNumber, bool Refresh);

    public sealed class Handler(CatalogSetStore store)
    {
        public async Task<Result<CatalogSetDetails>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            if (!SetNumber.TryNormalize(query.SetNumber, out var setNumber))
            {
                return SetErrors.InvalidSetNumber;
            }

            var result = await store.GetOrSynchronizeAsync(setNumber, query.Refresh, cancellationToken);
            return result.IsSuccess ? CatalogSetDetails.From(result.Value) : result.Error;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("catalog/sets/{setNumber}", async (
                    string setNumber,
                    bool? refresh,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(new Query(setNumber, refresh ?? false), ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("LookupCatalogSet")
                .WithTags("Catalog")
                .Produces<CatalogSetDetails>()
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
