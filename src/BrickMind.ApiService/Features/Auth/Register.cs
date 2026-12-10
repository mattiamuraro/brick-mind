using BrickMind.ApiService.Domain.Users;
using BrickMind.ApiService.Shared;
using FluentValidation;
using Microsoft.AspNetCore.Identity;

namespace BrickMind.ApiService.Features.Auth;

public static class Register
{
    public sealed record Command(string Email, string Password, string DisplayName);

    public sealed record Response(Guid Id, string Email, string DisplayName);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
            RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(User.DisplayNameMaxLength);
            RuleFor(x => x.Password).NotEmpty().MinimumLength(8);
        }
    }

    public sealed class Handler(
        UserManager<User> userManager,
        IValidator<Command> validator,
        TimeProvider timeProvider)
    {
        public async Task<Result<Response>> HandleAsync(Command command, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            if (await userManager.FindByEmailAsync(command.Email.Trim()) is not null)
            {
                return UserErrors.EmailAlreadyInUse;
            }

            var user = User.Create(command.Email, command.DisplayName, timeProvider.GetUtcNow().UtcDateTime);

            var identityResult = await userManager.CreateAsync(user, command.Password);
            if (!identityResult.Succeeded)
            {
                return Error.Validation(identityResult.Errors
                    .GroupBy(e => e.Code.Contains("Password", StringComparison.OrdinalIgnoreCase)
                        ? nameof(Command.Password)
                        : nameof(Command.Email))
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
            }

            return new Response(user.Id, user.Email!, user.DisplayName);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("auth/register", async (Command command, Handler handler, CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(command, ct);

                    return result.IsSuccess
                        ? Results.Created("/api/auth/me", result.Value)
                        : result.ToProblemDetails();
                })
                .AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicies.Auth)
                .WithName("Register")
                .WithTags("Auth")
                .Produces<Response>(StatusCodes.Status201Created)
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status429TooManyRequests)
                .ProducesProblem(StatusCodes.Status409Conflict);
        }
    }
}
