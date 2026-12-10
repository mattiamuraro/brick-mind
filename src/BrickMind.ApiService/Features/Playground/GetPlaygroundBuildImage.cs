using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Immagine (SVG) del modello finito o di un passo delle istruzioni: i pezzi del passo sono evidenziati,
/// quelli dei passi precedenti attenuati. Una versione del progetto completo non cambia più: l'immagine è
/// tenuta in memoria sul server (<see cref="PlaygroundImageCache"/>) e, se l'indirizzo contiene la versione
/// (<c>?v=</c>, vedi <see cref="BuildDetails.Version"/>), anche dal browser senza scadenza.
/// </summary>
public static class GetPlaygroundBuildImage
{
    internal const string ContentType = "image/svg+xml";

    /// <summary>Indirizzo con la versione: il contenuto non cambierà mai.</summary>
    internal const string VersionedCacheControl = "private, max-age=31536000, immutable";

    /// <summary>Indirizzo senza versione (client vecchi): il browser deve chiedere ogni volta.</summary>
    internal const string UnversionedCacheControl = "private, no-cache";

    /// <param name="Step">Passo da mostrare; <c>null</c> per il modello finito.</param>
    public sealed record Query(Guid UserId, Guid Id, int? Step);

    public sealed class Handler(AppDbContext dbContext, IBuildEngine engine, PlaygroundImageCache images)
    {
        public async Task<Result<string>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            // Prima la sola versione (lettura leggera): se l'immagine è già in memoria il progetto completo
            // non va né letto né deserializzato.
            var version = await dbContext.PlaygroundProjects
                .AsNoTracking()
                .Where(p => p.Id == query.Id && p.UserId == query.UserId)
                .Select(p => (int?)p.BuildVersion)
                .SingleOrDefaultAsync(cancellationToken);
            if (version is null)
            {
                return PlaygroundErrors.NotFound;
            }

            return await images.GetOrRenderAsync(
                $"build:{query.Id:N}:{version}:{query.Step}",
                () => RenderAsync(query, cancellationToken));
        }

        private async Task<Result<string>> RenderAsync(Query query, CancellationToken cancellationToken)
        {
            var plan = await PlaygroundProjects.FindBuildAsync(dbContext, query.UserId, query.Id, cancellationToken);
            if (plan.IsFailure)
            {
                return plan.Error;
            }

            if (query.Step is { } step && plan.Value.Steps.All(s => s.Number != step))
            {
                return PlaygroundErrors.StepNotFound;
            }

            var title = query.Step is { } number ? $"{plan.Value.Title}, passo {number}" : plan.Value.Title;
            return await engine.RenderAsync(new EngineRenderRequest(title, plan.Value.Placements!, query.Step), cancellationToken);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("playground/projects/{id:guid}/build/image", async (
                    Guid id,
                    int? step,
                    int? v,
                    ClaimsPrincipal principal,
                    HttpContext httpContext,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(new Query(userId, id, step), ct);
                    if (result.IsFailure)
                    {
                        return result.ToProblemDetails();
                    }

                    httpContext.Response.Headers[HeaderNames.CacheControl] =
                        v is null ? UnversionedCacheControl : VersionedCacheControl;
                    return Results.Text(result.Value, ContentType);
                })
                .RequireAuthorization()
                .WithName("GetPlaygroundBuildImage")
                .WithTags("Playground")
                .Produces<string>(StatusCodes.Status200OK, ContentType)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
