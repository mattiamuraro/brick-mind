using BrickMind.ApiService.Domain.Users;
using BrickMind.ApiService.Shared;
using FluentValidation;
using Microsoft.AspNetCore.Identity;

namespace BrickMind.ApiService.Features.Auth;

public static class Login
{
    public sealed record Command(string Email, string Password, bool RememberMe = false);

    public sealed record Response(Guid Id, string Email, string DisplayName);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
            RuleFor(x => x.Password).NotEmpty();
        }
    }

    public sealed class Handler(
        UserManager<User> userManager,
        SignInManager<User> signInManager,
        IValidator<Command> validator)
    {
        public async Task<Result<Response>> HandleAsync(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            var user = await userManager.FindByEmailAsync(command.Email.Trim());
            if (user is null)
            {
                return UserErrors.InvalidCredentials;
            }

            // Emette il cookie di autenticazione HttpOnly in caso di successo.
            var signIn = await signInManager.PasswordSignInAsync(
                user, command.Password, command.RememberMe, lockoutOnFailure: true);

            if (signIn.IsLockedOut)
            {
                return UserErrors.LockedOut;
            }

            if (!signIn.Succeeded)
            {
                return UserErrors.InvalidCredentials;
            }

            return new Response(user.Id, user.Email!, user.DisplayName);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("auth/login", async (Command command, Handler handler, CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(command, ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicies.Auth)
                .WithName("Login")
                .WithTags("Auth")
                .Produces<Response>()
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status401Unauthorized);
        }
    }
}
