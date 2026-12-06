using System.Security.Claims;
using BrickMind.ApiService.Domain.Users;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Dashboard;

/// <summary>
/// Dati della home/dashboard. Qui verranno aggiunti i contatori (set posseduti, pezzi, ecc.).
/// </summary>
public static class GetDashboard
{
    public sealed record Query(Guid UserId);

    public sealed record Response(string DisplayName, DateTime MemberSinceUtc);

    public sealed class Handler(AppDbContext dbContext)
    {
        public async Task<Result<Response>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            var response = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == query.UserId)
                .Select(u => new Response(u.DisplayName, u.CreatedAtUtc))
                .SingleOrDefaultAsync(cancellationToken);

            return response is null ? UserErrors.NotFound : response;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("dashboard", async (ClaimsPrincipal principal, Handler handler, CancellationToken ct) =>
                {
                    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(new Query(userId), ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("GetDashboard")
                .WithTags("Dashboard")
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status401Unauthorized);
        }
    }
}
