using System.Security.Claims;
using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Sets;

/// <summary>Rimuove un set dalla collezione (i dati di catalogo restano in cache).</summary>
public static class DeleteUserSet
{
    public sealed record Command(Guid UserId, Guid Id);

    public sealed class Handler(AppDbContext dbContext)
    {
        public async Task<Result> HandleAsync(Command command, CancellationToken cancellationToken)
        {
            var deleted = await dbContext.UserSets
                .Where(s => s.Id == command.Id && s.UserId == command.UserId)
                .ExecuteDeleteAsync(cancellationToken);

            return deleted == 0 ? Result.Failure(SetErrors.NotFound) : Result.Success();
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapDelete("sets/{id:guid}", async (Guid id, ClaimsPrincipal principal, Handler handler, CancellationToken ct) =>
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
                .WithName("DeleteUserSet")
                .WithTags("Sets")
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
