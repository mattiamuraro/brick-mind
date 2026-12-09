using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;
using Microsoft.Net.Http.Headers;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Immagine (SVG) del modello finito o di un passo delle istruzioni: i pezzi del passo sono evidenziati,
/// quelli dei passi precedenti attenuati. Il progetto completo non cambia più, quindi l'immagine è cacheabile.
/// </summary>
public static class GetPlaygroundBuildImage
{
    internal const string ContentType = "image/svg+xml";
    internal const int CacheSeconds = 7 * 24 * 3600;

    /// <param name="Step">Passo da mostrare; <c>null</c> per il modello finito.</param>
    public sealed record Query(Guid UserId, Guid Id, int? Step);

    public sealed class Handler(AppDbContext dbContext, IBuildEngine engine)
    {
        public async Task<Result<string>> HandleAsync(Query query, CancellationToken cancellationToken)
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

                    httpContext.Response.Headers[HeaderNames.CacheControl] = $"private, max-age={CacheSeconds}";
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
