using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>Valori di stato esposti dall'API (anche come filtro dell'elenco).</summary>
public static class ProjectStatuses
{
    public const string Ideation = "ideation";
    public const string Draft = "draft";
    public const string Completed = "completed";

    public static readonly IReadOnlySet<string> All = new HashSet<string>([Ideation, Draft, Completed]);

    public static string ToApi(PlaygroundProjectStatus status) => status switch
    {
        PlaygroundProjectStatus.Draft => Draft,
        PlaygroundProjectStatus.Completed => Completed,
        _ => Ideation
    };

    public static PlaygroundProjectStatus? Parse(string? value) => value switch
    {
        Ideation => PlaygroundProjectStatus.Ideation,
        Draft => PlaygroundProjectStatus.Draft,
        Completed => PlaygroundProjectStatus.Completed,
        _ => null
    };
}

/// <summary>Lavori del portale in background, come esposti dall'API.</summary>
public static class PlaygroundJobs
{
    public const string Reply = "reply";
    public const string Draft = "draft";
    public const string Build = "build";

    public const string Queued = "queued";
    public const string Running = "running";
    public const string Failed = "failed";

    public static string KindToApi(PlaygroundJobKind kind) => kind switch
    {
        PlaygroundJobKind.Draft => Draft,
        PlaygroundJobKind.Build => Build,
        _ => Reply
    };

    public static string? StateToApi(PlaygroundJobState state) => state switch
    {
        PlaygroundJobState.Queued => Queued,
        PlaygroundJobState.Running => Running,
        PlaygroundJobState.Failed => Failed,
        _ => null
    };

    /// <summary>
    /// Lavori della stessa corsia in attesa o in corso, richiesti prima di quello del progetto (di qualunque utente):
    /// quelli da aspettare prima che tocchi al progetto. <c>null</c> se il lavoro non è in coda.
    /// </summary>
    public static async Task<int?> CountAheadAsync(
        AppDbContext dbContext,
        Guid projectId,
        PlaygroundJobKind kind,
        PlaygroundJobState state,
        DateTime? requestedAtUtc,
        CancellationToken cancellationToken)
    {
        if (state != PlaygroundJobState.Queued || requestedAtUtc is not { } requestedAt)
        {
            return null;
        }

        var builds = kind == PlaygroundJobKind.Build;
        return await dbContext.PlaygroundProjects
            .Where(p => p.Id != projectId)
            .Where(p => p.JobState == PlaygroundJobState.Queued || p.JobState == PlaygroundJobState.Running)
            .Where(p => (p.JobKind == PlaygroundJobKind.Build) == builds)
            .CountAsync(p => p.JobRequestedAtUtc < requestedAt || p.JobState == PlaygroundJobState.Running, cancellationToken);
    }

    public static async Task<PlaygroundJobDetails?> DetailsAsync(
        AppDbContext dbContext,
        PlaygroundProject project,
        CancellationToken cancellationToken) =>
        StateToApi(project.JobState) is { } state
            ? new PlaygroundJobDetails(
                KindToApi(project.JobKind),
                state,
                project.JobState == PlaygroundJobState.Failed ? project.JobError : null,
                project.JobRequestedAtUtc ?? project.UpdatedAtUtc,
                await CountAheadAsync(dbContext, project.Id, project.JobKind, project.JobState, project.JobRequestedAtUtc, cancellationToken))
            : null;
}
