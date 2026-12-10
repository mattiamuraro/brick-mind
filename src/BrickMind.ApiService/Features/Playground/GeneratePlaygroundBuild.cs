using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Richiede la generazione del progetto completo dalla bozza corrente, anche di nuovo su un progetto già
/// completato (il precedente resta visibile finché il nuovo non è pronto). La generazione richiede da
/// decine di secondi a minuti, quindi avviene in background (<see cref="RunPlaygroundJob"/>):
/// la richiesta risponde subito con il progetto "in generazione" e il client ne segue lo stato.
/// Ripetere la richiesta mentre la generazione è in corso non ne avvia un'altra.
/// </summary>
public static class GeneratePlaygroundBuild
{
    public sealed class Handler(
        AppDbContext dbContext,
        PlaygroundJobQueue queue,
        PartInventory inventory,
        TimeProvider timeProvider,
        IOptions<PlaygroundOptions> options)
    {
        public async Task<Result<PlaygroundProjectDetails>> HandleAsync(
            Guid userId,
            Guid id,
            CancellationToken cancellationToken)
        {
            var project = await PlaygroundProjects.FindAsync(dbContext, userId, id, cancellationToken);
            if (project is null)
            {
                return PlaygroundErrors.NotFound;
            }

            if (!project.CanGenerateBuild)
            {
                return PlaygroundErrors.DraftRequired;
            }

            if (!project.IsBuilding)
            {
                if (project.IsBusy)
                {
                    return PlaygroundErrors.Busy;
                }

                if (await PlaygroundProjects.CheckJobQuotaAsync(
                        dbContext, userId, options.Value.MaxActiveJobsPerUser, cancellationToken) is { } quota)
                {
                    return quota;
                }

                await PlaygroundProjects.RequestJobAsync(
                    dbContext, queue, project, PlaygroundJobKind.Build, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            }

            return await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("playground/projects/{id:guid}/build", async (
                    Guid id,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(userId, id, ct);

                    return result.IsSuccess
                        ? Results.Accepted($"/api/playground/projects/{id}", result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .RequireRateLimiting(RateLimitPolicies.Playground)
                .WithName("GeneratePlaygroundBuild")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>(StatusCodes.Status202Accepted)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
        }
    }
}
