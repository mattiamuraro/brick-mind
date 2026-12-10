using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Lavori del portale dell'utente in attesa, in corso o non riusciti, su tutti i suoi progetti.
/// Il client lo segue mentre ci sono lavori attivi, per avvisare l'utente quando terminano anche se
/// nel frattempo sta usando un'altra pagina. Con <c>after</c> (la <see cref="Response.Version"/> già nota)
/// la risposta attende il primo cambiamento, fino a <see cref="MaxWait"/>: il client viene aggiornato
/// subito con poche richieste, invece di interrogare a intervalli fissi.
/// </summary>
public static class ListPlaygroundJobs
{
    /// <summary>Attesa massima di una richiesta con <c>after</c>, sotto i timeout tipici di proxy e browser.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(25);

    /// <param name="JobsAhead">Lavori da completare prima che tocchi a questo (solo se in coda).</param>
    public sealed record Item(
        Guid ProjectId,
        string Title,
        string Kind,
        string State,
        string? Error,
        DateTime RequestedAtUtc,
        int? JobsAhead);

    /// <param name="Version">Identifica il contenuto dell'elenco: da ripassare come <c>after</c>.</param>
    public sealed record Response(IReadOnlyList<Item> Items, string Version);

    public sealed class Handler(AppDbContext dbContext, PlaygroundJobQueue queue, TimeProvider timeProvider)
    {
        public async Task<Response> HandleAsync(
            Guid userId,
            string? after,
            TimeSpan maxWait,
            CancellationToken cancellationToken)
        {
            var started = timeProvider.GetTimestamp();
            while (true)
            {
                // I segnali vanno presi prima di leggere lo stato, per non perdere un cambiamento nel mezzo.
                // Si attende solo ciò che può cambiare la risposta: i lavori dell'utente e, se ne ha in coda,
                // l'avanzamento della coda (la posizione dipende dai lavori degli altri).
                var ownChange = queue.NextChangeFor(userId);
                var queueProgress = queue.NextQueueProgress;
                var response = await LoadAsync(userId, cancellationToken);
                var remaining = maxWait - timeProvider.GetElapsedTime(started);
                if (after is null || response.Version != after || remaining <= TimeSpan.Zero)
                {
                    return response;
                }

                var changed = response.Items.Any(i => i.State == PlaygroundJobs.Queued)
                    ? Task.WhenAny(ownChange, queueProgress)
                    : ownChange;
                var timeout = Task.Delay(remaining, timeProvider, cancellationToken);
                if (await Task.WhenAny(changed, timeout) == timeout)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return response;
                }
            }
        }

        private async Task<Response> LoadAsync(Guid userId, CancellationToken cancellationToken)
        {
            var rows = await dbContext.PlaygroundProjects
                .AsNoTracking()
                .Where(p => p.UserId == userId && p.JobState != PlaygroundJobState.None)
                .OrderBy(p => p.JobRequestedAtUtc)
                .Select(p => new { p.Id, p.Title, p.JobKind, p.JobState, p.JobError, p.JobRequestedAtUtc, p.UpdatedAtUtc })
                .ToListAsync(cancellationToken);

            // Posizione in coda: tutti i lavori attivi (di ogni utente) in una sola lettura.
            var active = rows.Any(r => r.JobState == PlaygroundJobState.Queued)
                ? await dbContext.PlaygroundProjects
                    .AsNoTracking()
                    .Where(p => p.JobState == PlaygroundJobState.Queued || p.JobState == PlaygroundJobState.Running)
                    .Select(p => new { p.Id, p.JobKind, p.JobState, p.JobRequestedAtUtc })
                    .ToListAsync(cancellationToken)
                : [];

            var items = rows
                .Select(row => new Item(
                    row.Id,
                    row.Title,
                    PlaygroundJobs.KindToApi(row.JobKind),
                    PlaygroundJobs.StateToApi(row.JobState)!,
                    row.JobState == PlaygroundJobState.Failed ? row.JobError : null,
                    row.JobRequestedAtUtc ?? row.UpdatedAtUtc,
                    row.JobState == PlaygroundJobState.Queued
                        ? active.Count(other =>
                            other.Id != row.Id
                            && (other.JobKind == PlaygroundJobKind.Build) == (row.JobKind == PlaygroundJobKind.Build)
                            && (other.JobState == PlaygroundJobState.Running || other.JobRequestedAtUtc < row.JobRequestedAtUtc))
                        : null))
                .ToList();

            return new Response(items, VersionOf(items));
        }

        private static string VersionOf(IReadOnlyList<Item> items)
        {
            var content = string.Join('|', items.Select(i => $"{i.ProjectId}:{i.Kind}:{i.State}:{i.JobsAhead}:{i.Title}"));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)), 0, 8);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("playground/jobs", async (
                    string? after,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    return Results.Ok(await handler.HandleAsync(userId, after, MaxWait, ct));
                })
                .RequireAuthorization()
                .WithName("ListPlaygroundJobs")
                .WithTags("Playground")
                .Produces<ListPlaygroundJobs.Response>();
        }
    }
}
