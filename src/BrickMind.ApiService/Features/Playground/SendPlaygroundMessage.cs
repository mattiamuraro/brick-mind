using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Messaggio dell'utente al portale. Il messaggio è salvato subito e la risposta arriva in background
/// (<see cref="RunPlaygroundJob"/>): durante l'ideazione il portale risponde con nuove domande; se esiste
/// già una bozza il messaggio è una richiesta di modifica e la bozza viene aggiornata.
/// </summary>
public static class SendPlaygroundMessage
{
    public sealed record Command(string Content);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Content)
                .NotEmpty().WithMessage("Scrivi un messaggio.")
                .MaximumLength(CreatePlaygroundProject.MessageMaxLength);
        }
    }

    public sealed class Handler(
        AppDbContext dbContext,
        PlaygroundJobQueue queue,
        PartInventory inventory,
        IValidator<Command> validator,
        TimeProvider timeProvider,
        IOptions<PlaygroundOptions> options)
    {
        public async Task<Result<PlaygroundProjectDetails>> HandleAsync(
            Guid userId,
            Guid id,
            Command command,
            CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            var project = await PlaygroundProjects.FindAsync(dbContext, userId, id, cancellationToken);
            if (project is null)
            {
                return PlaygroundErrors.NotFound;
            }

            if (PlaygroundProjects.CheckCanAsk(project) is { } error)
            {
                return error;
            }

            if (await PlaygroundProjects.CheckJobQuotaAsync(
                    dbContext, userId, options.Value.MaxActiveJobsPerUser, cancellationToken) is { } quota)
            {
                return quota;
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            project.AddMessage(PlaygroundMessageRole.User, command.Content, now);
            await PlaygroundProjects.RequestJobAsync(dbContext, queue, project, PlaygroundJobKind.Reply, now, cancellationToken);

            return await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("playground/projects/{id:guid}/messages", async (
                    Guid id,
                    Command command,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(userId, id, command, ct);

                    return result.IsSuccess
                        ? Results.Accepted($"/api/playground/projects/{id}", result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .RequireRateLimiting(RateLimitPolicies.Playground)
                .WithName("SendPlaygroundMessage")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>(StatusCodes.Status202Accepted)
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
        }
    }
}
