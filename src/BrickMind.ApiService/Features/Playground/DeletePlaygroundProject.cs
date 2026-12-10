using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>Elimina un progetto con la sua conversazione.</summary>
public static class DeletePlaygroundProject
{
    public sealed record Command(Guid UserId, Guid Id);

    public sealed class Handler(AppDbContext dbContext, PlaygroundJobQueue queue)
    {
        public async Task<Result> HandleAsync(Command command, CancellationToken cancellationToken)
        {
            // I messaggi vengono eliminati in cascata dal database.
            var deleted = await dbContext.PlaygroundProjects
                .Where(p => p.Id == command.Id && p.UserId == command.UserId)
                .ExecuteDeleteAsync(cancellationToken);

            if (deleted == 0)
            {
                return Result.Failure(PlaygroundErrors.NotFound);
            }

            // Il portale smette di lavorare a un progetto che non c'è più.
            queue.Cancel(command.Id, command.UserId);
            return Result.Success();
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapDelete("playground/projects/{id:guid}", async (
                    Guid id,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(new Command(userId, id), ct);

                    return result.IsSuccess
                        ? Results.NoContent()
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("DeletePlaygroundProject")
                .WithTags("Playground")
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
