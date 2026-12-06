using BrickMind.ApiService.Domain.Users;
using BrickMind.ApiService.Shared;
using Microsoft.AspNetCore.Identity;

namespace BrickMind.ApiService.Features.Auth;

public static class Logout
{
    public sealed class Handler(SignInManager<User> signInManager)
    {
        public async Task<Result> HandleAsync()
        {
            await signInManager.SignOutAsync();
            return Result.Success();
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("auth/logout", async (Handler handler) =>
                {
                    var result = await handler.HandleAsync();

                    return result.IsSuccess
                        ? Results.NoContent()
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("Logout")
                .WithTags("Auth")
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status401Unauthorized);
        }
    }
}
