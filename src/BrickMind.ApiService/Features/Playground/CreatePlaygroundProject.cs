using System.Security.Claims;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Avvia un progetto nel Playground a partire dall'idea descritta in linguaggio naturale. Il progetto
/// è creato subito; il portale risponde in background (<see cref="RunPlaygroundJob"/>) con le prime
/// domande per raffinare l'idea.
/// </summary>
public static class CreatePlaygroundProject
{
    /// <summary>Lunghezza massima di un messaggio scritto dall'utente.</summary>
    public const int MessageMaxLength = 2000;

    internal const int ProvisionalTitleLength = 60;

    /// <param name="Idea">Descrizione iniziale della costruzione.</param>
    /// <param name="UseOwnedPartsOnly">Progettare solo con i pezzi dei set della collezione.</param>
    /// <param name="HighlightMissingParts">Evidenziare nella distinta i pezzi che l'utente non possiede.</param>
    public sealed record Command(string Idea, bool UseOwnedPartsOnly = false, bool HighlightMissingParts = false);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Idea)
                .NotEmpty().WithMessage("Descrivi cosa vorresti costruire.")
                .MaximumLength(MessageMaxLength);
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
            Command command,
            CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            if (await PlaygroundProjects.CheckJobQuotaAsync(
                    dbContext, userId, options.Value.MaxActiveJobsPerUser, cancellationToken) is { } quota)
            {
                return quota;
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            var project = PlaygroundProject.Create(
                userId,
                ProvisionalTitle(command.Idea),
                command.UseOwnedPartsOnly,
                command.HighlightMissingParts,
                now);
            project.AddMessage(PlaygroundMessageRole.User, command.Idea, now);

            dbContext.PlaygroundProjects.Add(project);
            await PlaygroundProjects.RequestJobAsync(dbContext, queue, project, PlaygroundJobKind.Reply, now, cancellationToken);

            return await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
        }

        /// <summary>Titolo provvisorio: la prima riga dell'idea, finché il portale non ne propone uno.</summary>
        internal static string ProvisionalTitle(string idea)
        {
            var firstLine = idea.Trim().Split('\n', 2)[0].Trim();
            return firstLine.Length <= ProvisionalTitleLength
                ? firstLine
                : firstLine[..ProvisionalTitleLength].TrimEnd() + "…";
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("playground/projects", async (
                    Command command,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(userId, command, ct);

                    return result.IsSuccess
                        ? Results.Created($"/api/playground/projects/{result.Value.Id}", result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .RequireRateLimiting(RateLimitPolicies.Playground)
                .WithName("CreatePlaygroundProject")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>(StatusCodes.Status201Created)
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status429TooManyRequests);
        }
    }
}
