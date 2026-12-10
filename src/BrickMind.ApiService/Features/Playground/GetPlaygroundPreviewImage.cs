using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Anteprima (SVG) del risultato durante ideazione e bozza: l'ultimo schizzo 3D del progettista,
/// trasformato in mattoncini reali dal motore (con i soli pezzi propri, se richiesto) e disegnato.
/// Ogni schizzo ha una versione diversa, quindi l'immagine è cacheabile: in memoria sul server
/// (<see cref="PlaygroundImageCache"/>, chiave con versione, titolo e pezzi disponibili) e nel browser.
/// </summary>
public static class GetPlaygroundPreviewImage
{
    internal const int CacheSeconds = 24 * 3600;

    public sealed record Query(Guid UserId, Guid Id);

    public sealed class Handler(AppDbContext dbContext, IBuildEngine engine, PartInventory inventory, PlaygroundImageCache images)
    {
        public async Task<Result<string>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            var project = await dbContext.PlaygroundProjects
                .AsNoTracking()
                .Where(p => p.Id == query.Id && p.UserId == query.UserId)
                .Select(p => new { p.Title, p.PreviewSceneJson, p.PreviewVersion, p.UseOwnedPartsOnly })
                .SingleOrDefaultAsync(cancellationToken);
            if (project is null)
            {
                return PlaygroundErrors.NotFound;
            }

            if (project.PreviewSceneJson is null)
            {
                return PlaygroundErrors.PreviewUnavailable;
            }

            // Con i soli pezzi propri l'anteprima dipende anche dall'inventario (in cache, vedi PartInventory).
            var owned = project.UseOwnedPartsOnly ? await inventory.GetAsync(query.UserId, cancellationToken) : null;
            var key = $"preview:{query.Id:N}:{project.PreviewVersion}:{owned?.Fingerprint ?? "all"}:{project.Title}";

            return await images.GetOrRenderAsync(key, async () =>
            {
                var scene = DesignJson.Deserialize<BuildScene>(project.PreviewSceneJson);
                if (scene is null)
                {
                    return PlaygroundErrors.PreviewUnavailable;
                }

                var stock = owned?.Items
                    .Select(p => new EngineInventoryItem(p.PartNumber, p.ColorName, p.Quantity))
                    .ToList();

                return await engine.PreviewAsync(
                    new EngineBuildRequest($"{project.Title}, anteprima", scene, stock, BuildEngineModes.Repair),
                    cancellationToken);
            });
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("playground/projects/{id:guid}/preview/image", async (
                    Guid id,
                    ClaimsPrincipal principal,
                    HttpContext httpContext,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(new Query(userId, id), ct);
                    if (result.IsFailure)
                    {
                        return result.ToProblemDetails();
                    }

                    httpContext.Response.Headers[HeaderNames.CacheControl] = $"private, max-age={CacheSeconds}";
                    return Results.Text(result.Value, GetPlaygroundBuildImage.ContentType);
                })
                .RequireAuthorization()
                .WithName("GetPlaygroundPreviewImage")
                .WithTags("Playground")
                .Produces<string>(StatusCodes.Status200OK, GetPlaygroundBuildImage.ContentType)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
