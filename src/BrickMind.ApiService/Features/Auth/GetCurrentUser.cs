using BrickMind.ApiService.Domain.Users;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Auth;

public static class GetCurrentUser
{
    public sealed record Query(Guid UserId);

    public sealed record Response(Guid Id, string Email, string DisplayName);

    public sealed class Handler(AppDbContext dbContext)
    {
        public async Task<Result<Response>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            var response = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == query.UserId)
                .Select(u => new Response(u.Id, u.Email!, u.DisplayName))
                .SingleOrDefaultAsync(cancellationToken);

            return response is null ? UserErrors.NotFound : response;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("auth/me", async (CurrentUser user, Handler handler, CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(new Query(user.Id), ct);

                    return result.ToHttpResult(value => Results.Ok(value));
                })
                .RequireAuthorization()
                .WithName("GetCurrentUser")
                .WithTags("Auth")
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status401Unauthorized);
        }
    }
}
