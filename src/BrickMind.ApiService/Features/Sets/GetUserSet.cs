using System.Security.Claims;
using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Sets;

public static class GetUserSet
{
    public sealed record Query(Guid UserId, Guid Id);

    public sealed class Handler(AppDbContext dbContext)
    {
        public async Task<Result<UserSetDetails>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            var userSet = await dbContext.UserSets
                .AsNoTracking()
                .Include(s => s.Set!).ThenInclude(c => c.Images)
                .Include(s => s.Set!).ThenInclude(c => c.Parts)
                .AsSplitQuery()
                .SingleOrDefaultAsync(s => s.Id == query.Id && s.UserId == query.UserId, cancellationToken);

            return userSet is null
                ? SetErrors.NotFound
                : UserSetDetails.From(userSet, userSet.Set!);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("sets/{id:guid}", async (Guid id, ClaimsPrincipal principal, Handler handler, CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(new Query(userId, id), ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("GetUserSet")
                .WithTags("Sets")
                .Produces<UserSetDetails>()
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
