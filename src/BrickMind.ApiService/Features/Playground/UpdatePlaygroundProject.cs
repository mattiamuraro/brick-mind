using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>Rinomina il progetto e cambia le opzioni sui pezzi (uso dei soli pezzi propri, evidenziazione dei mancanti).</summary>
public static class UpdatePlaygroundProject
{
    public sealed record Command(string Title, bool UseOwnedPartsOnly, bool HighlightMissingParts);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Title)
                .NotEmpty().WithMessage("Il titolo è obbligatorio.")
                .MaximumLength(PlaygroundProject.TitleMaxLength);
        }
    }

    public sealed class Handler(
        AppDbContext dbContext,
        PartInventory inventory,
        IValidator<Command> validator,
        TimeProvider timeProvider)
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

            // Il servizio in background può aggiornare il progetto proprio ora (fine di un lavoro):
            // in quel caso si riapplica la modifica allo stato aggiornato.
            for (var attempt = 1; ; attempt++)
            {
                var project = await PlaygroundProjects.FindAsync(dbContext, userId, id, cancellationToken);
                if (project is null)
                {
                    return PlaygroundErrors.NotFound;
                }

                if (project.IsCompleted && command.UseOwnedPartsOnly != project.UseOwnedPartsOnly)
                {
                    return PlaygroundErrors.OwnedPartsLocked;
                }

                if (project.IsBuilding && command.UseOwnedPartsOnly != project.UseOwnedPartsOnly)
                {
                    return PlaygroundErrors.Building;
                }

                var now = timeProvider.GetUtcNow().UtcDateTime;
                project.Rename(command.Title, now);
                project.UpdateOptions(command.UseOwnedPartsOnly, command.HighlightMissingParts, now);
                try
                {
                    await dbContext.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateConcurrencyException) when (attempt < 2)
                {
                    dbContext.ChangeTracker.Clear();
                    continue;
                }

                return await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
            }
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPut("playground/projects/{id:guid}", async (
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
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("UpdatePlaygroundProject")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>()
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
        }
    }
}
