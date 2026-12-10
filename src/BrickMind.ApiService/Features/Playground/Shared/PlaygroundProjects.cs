using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>Operazioni comuni alle slice del Playground.</summary>
internal static class PlaygroundProjects
{
    /// <summary>Progetto dell'utente con la conversazione (tracciato, pronto per le modifiche).</summary>
    public static Task<PlaygroundProject?> FindAsync(
        AppDbContext dbContext,
        Guid userId,
        Guid id,
        CancellationToken cancellationToken) =>
        dbContext.PlaygroundProjects
            .Include(p => p.Messages)
            .SingleOrDefaultAsync(p => p.Id == id && p.UserId == userId, cancellationToken);

    /// <summary>
    /// Il progetto può ricevere un nuovo lavoro del portale (messaggio o bozza): non è completo,
    /// il portale non ci sta già lavorando e la conversazione non è troppo lunga.
    /// </summary>
    public static Error? CheckCanAsk(PlaygroundProject project) =>
        project.IsCompleted ? PlaygroundErrors.Completed
        : project.IsBuilding ? PlaygroundErrors.Building
        : project.IsBusy ? PlaygroundErrors.Busy
        : !project.CanAddMessages ? PlaygroundErrors.ConversationTooLong
        : null;

    /// <summary>
    /// L'utente può chiedere un altro lavoro del portale: non ha già <paramref name="maxActiveJobs"/>
    /// lavori in attesa o in corso (su qualunque progetto). <c>0</c> disattiva il limite.
    /// </summary>
    public static async Task<Error?> CheckJobQuotaAsync(
        AppDbContext dbContext,
        Guid userId,
        int maxActiveJobs,
        CancellationToken cancellationToken)
    {
        if (maxActiveJobs <= 0)
        {
            return null;
        }

        var active = await dbContext.PlaygroundProjects
            .Where(p => p.UserId == userId)
            .CountAsync(p => p.JobState == PlaygroundJobState.Queued || p.JobState == PlaygroundJobState.Running, cancellationToken);

        return active >= maxActiveJobs ? PlaygroundErrors.TooManyJobs(maxActiveJobs) : null;
    }

    /// <summary>Accoda un lavoro del portale e salva il progetto (che il client seguirà).</summary>
    public static async Task RequestJobAsync(
        AppDbContext dbContext,
        PlaygroundJobQueue queue,
        PlaygroundProject project,
        PlaygroundJobKind kind,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        project.RequestJob(kind, nowUtc);
        await dbContext.SaveChangesAsync(cancellationToken);
        queue.Enqueue(project.Id, project.UserId, kind);
    }

    /// <summary>Progetto completo dell'utente in sola lettura, senza conversazione (immagini e download).</summary>
    public static async Task<Result<BuildPlan>> FindBuildAsync(
        AppDbContext dbContext,
        Guid userId,
        Guid id,
        CancellationToken cancellationToken)
    {
        var buildJson = await dbContext.PlaygroundProjects
            .AsNoTracking()
            .Where(p => p.Id == id && p.UserId == userId)
            .Select(p => new { p.BuildJson })
            .SingleOrDefaultAsync(cancellationToken);
        if (buildJson is null)
        {
            return PlaygroundErrors.NotFound;
        }

        var plan = DesignJson.Deserialize<BuildPlan>(buildJson.BuildJson);
        return plan is { Placements.Count: > 0 } ? plan : PlaygroundErrors.ModelUnavailable;
    }

    /// <summary>
    /// Contesto per il progettista: conversazione, bozza e schizzo correnti e, se richiesto, i pezzi disponibili.
    /// </summary>
    public static async Task<DesignRequest> CreateRequestAsync(
        PlaygroundProject project,
        PartInventory inventory,
        CancellationToken cancellationToken)
    {
        var available = project.UseOwnedPartsOnly
            ? (await inventory.GetAsync(project.UserId, cancellationToken)).Items
            : null;

        return new DesignRequest(
            project.Messages
                .OrderBy(m => m.Sequence)
                .Select(m => new DesignMessage(m.Role, m.Content))
                .ToList(),
            DesignJson.Deserialize<DesignDraft>(project.DraftJson),
            available,
            Sketch: DesignJson.Deserialize<BuildScene>(project.PreviewSceneJson),
            Brief: DesignJson.Deserialize<DesignBrief>(project.BriefJson));
    }

    /// <summary>
    /// Unisce al riepilogo corrente l'aggiornamento del portale e lo salva sul progetto; restituisce il risultato.
    /// </summary>
    public static DesignBrief ApplyBrief(PlaygroundProject project, DesignBrief? current, DesignBrief? update, DateTime nowUtc)
    {
        var merged = (current ?? new DesignBrief()).Merge(update);
        if (!merged.IsEmpty && merged != current)
        {
            project.SetBrief(DesignJson.Serialize(merged), nowUtc);
        }

        return merged;
    }

    /// <summary>Salva il nuovo schizzo del progettista come anteprima; senza schizzo resta il precedente.</summary>
    public static void ApplySketch(PlaygroundProject project, BuildScene? sketch, DateTime nowUtc)
    {
        if (sketch is not null)
        {
            project.SetPreview(DesignJson.Serialize(sketch), nowUtc);
        }
    }

    /// <summary>Colore principale: quello del pezzo più usato (o il primo colore della bozza).</summary>
    public static string? CoverColor(BuildPlan plan) =>
        plan.Parts
            .GroupBy(p => p.ColorName, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Sum(p => p.Quantity))
            .Select(g => g.Select(p => p.ColorRgb).FirstOrDefault(rgb => rgb is not null) ?? BrickColors.ToRgb(g.Key))
            .FirstOrDefault(rgb => rgb is not null);

    public static string? CoverColor(DesignDraft draft) =>
        draft.Colors.Select(BrickColors.ToRgb).FirstOrDefault(rgb => rgb is not null);
}
