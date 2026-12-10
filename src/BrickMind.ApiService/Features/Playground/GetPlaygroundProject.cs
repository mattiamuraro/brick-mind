using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

public static class GetPlaygroundProject
{
    public sealed record Query(Guid UserId, Guid Id);

    public sealed class Handler(AppDbContext dbContext, PartInventory inventory)
    {
        public async Task<Result<PlaygroundProjectDetails>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            var project = await dbContext.PlaygroundProjects
                .AsNoTracking()
                .Include(p => p.Messages)
                .SingleOrDefaultAsync(p => p.Id == query.Id && p.UserId == query.UserId, cancellationToken);

            return project is null
                ? PlaygroundErrors.NotFound
                : await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("playground/projects/{id:guid}", async (
                    Guid id,
                    CurrentUser user,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(new Query(user.Id, id), ct);

                    return result.ToHttpResult(value => Results.Ok(value));
                })
                .RequireAuthorization()
                .WithName("GetPlaygroundProject")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>()
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
