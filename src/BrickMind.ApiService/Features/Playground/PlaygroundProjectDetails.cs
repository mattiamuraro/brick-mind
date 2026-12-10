using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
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

/// <summary>Lavoro del portale in background su un progetto.</summary>
/// <param name="Kind"><c>reply</c> (risposta a un messaggio), <c>draft</c> (bozza) o <c>build</c> (progetto completo).</param>
/// <param name="State"><c>queued</c>, <c>running</c> o <c>failed</c>.</param>
/// <param name="Error">Motivo dell'insuccesso (solo se <c>failed</c>).</param>
/// <param name="RequestedAtUtc">Momento della richiesta.</param>
/// <param name="JobsAhead">Lavori da completare prima che tocchi a questo (solo se <c>queued</c>).</param>
public sealed record PlaygroundJobDetails(string Kind, string State, string? Error, DateTime RequestedAtUtc, int? JobsAhead);

public sealed record PlaygroundMessageItem(Guid Id, string Role, string Content, DateTime CreatedAtUtc);

/// <param name="ColorRgb">Colore in esadecimale senza <c>#</c>, se noto.</param>
/// <param name="OwnedQuantity">Pezzi posseduti nella collezione; <c>null</c> se il confronto non è richiesto.</param>
/// <param name="MissingQuantity">Pezzi da procurarsi; <c>null</c> se il confronto non è richiesto.</param>
public sealed record BuildPartDetails(
    string PartNumber,
    string Name,
    string ColorName,
    string? ColorRgb,
    string? ImageUrl,
    int Quantity,
    long? OwnedQuantity,
    int? MissingQuantity);

public sealed record BuildStepDetails(int Number, string Title, string Instructions, IReadOnlyList<BuildPartDetails> Parts);

/// <summary>Confronto tra la distinta del progetto e i pezzi della collezione.</summary>
/// <param name="MissingPartCount">Pezzi mancanti in totale.</param>
/// <param name="MissingLineCount">Righe della distinta (pezzo + colore) con almeno un pezzo mancante.</param>
public sealed record PartAvailabilitySummary(int RequiredPartCount, int MissingPartCount, int MissingLineCount);

/// <param name="HasModel">
/// Il progetto ha il modello verificato dal motore: immagini dei passi e file LDraw disponibili.
/// </param>
/// <param name="Warnings">Adattamenti applicati dal motore per rendere il modello costruibile.</param>
/// <param name="Version">
/// Versione del progetto completo (cambia a ogni rigenerazione): va nell'indirizzo delle immagini
/// (<c>playground/projects/{id}/build/image?v=…</c>), che così restano in cache finché non cambia.
/// </param>
public sealed record BuildDetails(
    int Version,
    string Title,
    string Description,
    string? Dimensions,
    string? Difficulty,
    int PartCount,
    IReadOnlyList<BuildPartDetails> Parts,
    IReadOnlyList<BuildStepDetails> Steps,
    PartAvailabilitySummary? Availability,
    bool HasModel,
    IReadOnlyList<string> Warnings);

/// <summary>Progetto con conversazione, bozza corrente e (se generato) progetto completo.</summary>
/// <param name="PreviewVersion">
/// Versione dello schizzo 3D mostrato come anteprima (0 = nessuno): l'immagine è su
/// <c>playground/projects/{id}/preview/image</c>.
/// </param>
/// <param name="CanSendMessages">L'utente può ancora scrivere al portale.</param>
/// <param name="Job">Lavoro del portale in attesa, in corso o non riuscito; <c>null</c> se non ce n'è.</param>
public sealed record PlaygroundProjectDetails(
    Guid Id,
    string Title,
    string Status,
    bool UseOwnedPartsOnly,
    bool HighlightMissingParts,
    bool IsReadyForDraft,
    int DraftVersion,
    int PreviewVersion,
    int PartCount,
    string? CoverColorRgb,
    bool CanSendMessages,
    IReadOnlyList<PlaygroundMessageItem> Messages,
    DesignDraft? Draft,
    BuildDetails? Build,
    PlaygroundJobDetails? Job,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc)
{
    /// <summary>
    /// Il confronto con la collezione è calcolato a ogni lettura: se l'utente aggiunge set,
    /// i pezzi mancanti si aggiornano senza rigenerare il progetto.
    /// </summary>
    public static async Task<PlaygroundProjectDetails> CreateAsync(
        AppDbContext dbContext,
        PlaygroundProject project,
        PartInventory inventory,
        CancellationToken cancellationToken)
    {
        var plan = DesignJson.Deserialize<BuildPlan>(project.BuildJson);
        var owned = plan is null ? OwnedParts.Empty : await inventory.GetAsync(project.UserId, cancellationToken);
        var job = await PlaygroundJobs.DetailsAsync(dbContext, project, cancellationToken);

        return From(project, plan, owned, job);
    }

    internal static PlaygroundProjectDetails From(
        PlaygroundProject project,
        BuildPlan? plan,
        OwnedParts owned,
        PlaygroundJobDetails? job = null) =>
        new(
            project.Id,
            project.Title,
            ProjectStatuses.ToApi(project.Status),
            project.UseOwnedPartsOnly,
            project.HighlightMissingParts,
            project.IsReadyForDraft,
            project.DraftVersion,
            project.PreviewVersion,
            project.PartCount,
            project.CoverColorRgb,
            project.CanAddMessages,
            project.Messages
                .OrderBy(m => m.Sequence)
                .Select(m => new PlaygroundMessageItem(
                    m.Id,
                    m.Role == PlaygroundMessageRole.User ? "user" : "assistant",
                    m.Content,
                    m.CreatedAtUtc))
                .ToList(),
            DesignJson.Deserialize<DesignDraft>(project.DraftJson),
            plan is null ? null : ToDetails(plan, project.BuildVersion, owned, ShowsAvailability(project)),
            job,
            project.CreatedAtUtc,
            project.UpdatedAtUtc);

    /// <summary>Con i soli pezzi propri il confronto è sempre mostrato (evidenzia eventuali sforamenti).</summary>
    internal static bool ShowsAvailability(PlaygroundProject project) =>
        project.UseOwnedPartsOnly || project.HighlightMissingParts;

    private static BuildDetails ToDetails(BuildPlan plan, int version, OwnedParts owned, bool showAvailability)
    {
        var parts = plan.Parts.Select(p => ToDetails(p, owned, showAvailability)).ToList();
        var steps = plan.Steps
            .Select(s => new BuildStepDetails(
                s.Number,
                s.Title,
                s.Instructions,
                s.Parts.Select(p => ToDetails(p, owned, withAvailability: false)).ToList()))
            .ToList();

        var availability = showAvailability
            ? new PartAvailabilitySummary(
                plan.PartCount,
                parts.Sum(p => p.MissingQuantity ?? 0),
                parts.Count(p => p.MissingQuantity > 0))
            : null;

        return new BuildDetails(
            version,
            plan.Title,
            plan.Description,
            plan.Dimensions,
            plan.Difficulty,
            plan.PartCount,
            parts,
            steps,
            availability,
            plan.Placements is { Count: > 0 },
            plan.Warnings?.Select(w => w.Message).ToList() ?? []);
    }

    private static BuildPartDetails ToDetails(BuildPart part, OwnedParts owned, bool withAvailability)
    {
        var match = owned.Find(part.PartNumber, part.ColorName);
        var ownedQuantity = match?.Quantity ?? 0;

        return new BuildPartDetails(
            part.PartNumber,
            match?.Name ?? part.Name,
            part.ColorName,
            part.ColorRgb ?? match?.ColorRgb ?? BrickColors.ToRgb(part.ColorName),
            match?.ImageUrl,
            part.Quantity,
            withAvailability ? ownedQuantity : null,
            withAvailability ? (int)Math.Max(0, part.Quantity - ownedQuantity) : null);
    }
}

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
