using System.Security.Claims;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Annulla il lavoro del portale in attesa o in corso (risposta, bozza o progetto completo), oppure
/// archivia quello non riuscito. Un messaggio rimasto senza risposta resta nella conversazione:
/// l'utente può scriverne un altro.
/// </summary>
public static class CancelPlaygroundJob
{
    public sealed class Handler(
        AppDbContext dbContext,
        PlaygroundJobQueue queue,
        PartInventory inventory,
        TimeProvider timeProvider)
    {
        public async Task<Result<PlaygroundProjectDetails>> HandleAsync(
            Guid userId,
            Guid id,
            CancellationToken cancellationToken)
        {
            var project = await PlaygroundProjects.FindAsync(dbContext, userId, id, cancellationToken);
            if (project is null)
            {
                return PlaygroundErrors.NotFound;
            }

            if (project.JobState == Data.Playground.PlaygroundJobState.None)
            {
                return PlaygroundErrors.NoJob;
            }

            project.CancelJob(timeProvider.GetUtcNow().UtcDateTime);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Il lavoro è terminato proprio ora: si mostra il suo esito.
                dbContext.ChangeTracker.Clear();
                project = await PlaygroundProjects.FindAsync(dbContext, userId, id, cancellationToken);
                return project is null
                    ? PlaygroundErrors.NotFound
                    : await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
            }

            // Ferma il modello se sta già lavorando: il suo esito non verrebbe comunque salvato.
            queue.Cancel(project.Id, userId);

            return await PlaygroundProjectDetails.CreateAsync(dbContext, project, inventory, cancellationToken);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapDelete("playground/projects/{id:guid}/job", async (
                    Guid id,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(userId, id, ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("CancelPlaygroundJob")
                .WithTags("Playground")
                .Produces<PlaygroundProjectDetails>()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
        }
    }
}
