using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Richiede la bozza (o una nuova bozza da capo) a partire dalla conversazione; il portale la prepara
/// in background (<see cref="RunPlaygroundJob"/>). Di solito il portale la propone quando ha raccolto
/// abbastanza informazioni, ma l'utente può chiederla in qualunque momento.
/// </summary>
public static class GeneratePlaygroundDraft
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

            if (PlaygroundProjects.CheckCanAsk(project) is { } error)
            {
                return error;
            }

            if (await PlaygroundProjects.CheckJobQuotaAsync(
                    dbContext, userId, options.Value.MaxActiveJobsPerUser, cancellationToken) is { } quota)
            {
                return quota;
            }

            await PlaygroundProjects.RequestJobAsync(
                dbContext, queue, project, PlaygroundJobKind.Draft, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

            return await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("playground/projects/{id:guid}/draft", async (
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
                .WithName("GeneratePlaygroundDraft")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>(StatusCodes.Status202Accepted)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
        }
    }
}
