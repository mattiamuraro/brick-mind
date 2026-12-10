using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>Rimette in coda il lavoro del portale non riuscito (risposta, bozza o progetto completo).</summary>
public static class RetryPlaygroundJob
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

            if (project.JobState != PlaygroundJobState.Failed)
            {
                return PlaygroundErrors.NothingToRetry;
            }

            // Su un progetto completato si può riprovare solo la rigenerazione del progetto completo.
            if (project.IsCompleted && project.JobKind != PlaygroundJobKind.Build)
            {
                return PlaygroundErrors.Completed;
            }

            if (await PlaygroundProjects.CheckJobQuotaAsync(
                    dbContext, userId, options.Value.MaxActiveJobsPerUser, cancellationToken) is { } quota)
            {
                return quota;
            }

            project.RetryJob(timeProvider.GetUtcNow().UtcDateTime);
            await dbContext.SaveChangesAsync(cancellationToken);
            queue.Enqueue(project.Id, project.UserId, project.JobKind);

            return await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("playground/projects/{id:guid}/job/retry", async (
                    Guid id,
                    CurrentUser user,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(user.Id, id, ct);

                    return result.ToHttpResult(value => Results.Accepted($"/api/playground/projects/{id}", value));
                })
                .RequireAuthorization()
                .RequireRateLimiting(RateLimitPolicies.Playground)
                .WithName("RetryPlaygroundJob")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>(StatusCodes.Status202Accepted)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
        }
    }
}
