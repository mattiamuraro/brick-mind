using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Features.Playground;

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
