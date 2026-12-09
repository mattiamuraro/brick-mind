using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Infrastructure.Playground;

/// <summary>
/// Progettista fittizio (provider <c>Sample</c>): risposte deterministiche per test e sviluppo offline.
/// Fa domande finché l'utente non ha scritto <see cref="MessagesBeforeReady"/> messaggi, poi propone la bozza.
/// Il progetto completo è una scena fissa, trasformata in pezzi reali dal motore di costruzione.
/// </summary>
public sealed class SampleBuildDesigner : IBuildDesigner
{
    public const int MessagesBeforeReady = 2;
    internal const int MaxTitleLength = 40;

    /// <summary>Casetta bianca con porta e tetto rosso, su base verde (progetto senza vincoli).</summary>
    internal static readonly BuildScene DefaultScene = new(
        [
            new SceneShape("box", 0, 0, 0, Width: 8, Depth: 6, Height: 3, Color: "White"),
            new SceneShape("box", 1, 0, 1, Width: 6, Depth: 4, Height: 3, Carve: true),
            new SceneShape("box", 3, 0, 5, Width: 2, Depth: 1, Height: 2, Carve: true),
            new SceneShape("roof", 0, 3, 0, Width: 8, Depth: 6, Height: 3, Axis: "x", Color: "Red")
        ],
        Base: true,
        BaseColor: "Green");

    internal const int EstimatedPartCount = 30;

    public Task<Result<DesignerReply>> ReplyAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        var lastMessage = request.Conversation.LastOrDefault(m => m.Role == PlaygroundMessageRole.User)?.Content ?? string.Empty;

        if (request.CurrentDraft is { } current)
        {
            var updated = current with
            {
                Features = [.. current.Features, $"Modifica richiesta: {lastMessage}"]
            };
            return Ok(new DesignerReply(
                "Ho aggiornato la bozza con le tue indicazioni.", true, current.Title, updated, SceneFor(request)));
        }

        var ready = UserMessages(request) >= MessagesBeforeReady;
        var message = ready
            ? "Perfetto, ho tutte le informazioni: posso generare una prima bozza."
            : "Bella idea! Quanto dovrebbe essere grande e quali colori preferisci?";

        // Lo schizzo arriva quando l'idea è abbastanza definita, come farebbe il progettista reale.
        return Ok(new DesignerReply(message, ready, TitleFrom(request), null, ready ? SceneFor(request) : null));
    }

    public Task<Result<DraftProposal>> DraftAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        var idea = request.Conversation.FirstOrDefault(m => m.Role == PlaygroundMessageRole.User)?.Content ?? string.Empty;
        var scene = SceneFor(request);

        var draft = new DesignDraft(
            TitleFrom(request),
            $"Bozza basata sulla tua idea: {idea}",
            ["Struttura compatta su base", "Pareti sfalsate per maggiore solidità"],
            "circa 8 x 6 bottoncini, alto 6 cm",
            EstimatedPartCount,
            scene.Shapes.Select(s => s.Color).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        return Ok(new DraftProposal(draft, scene));
    }

    public Task<Result<DesignedModel>> BuildAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        var title = request.CurrentDraft?.Title ?? TitleFrom(request);
        return Ok(new DesignedModel(title, $"Progetto completo di \"{title}\".", "Facile", request.Sketch ?? SceneFor(request)));
    }

    /// <summary>
    /// Con il vincolo "solo pezzi propri": un blocco 4 x 2 alto due mattoncini nel colore più abbondante
    /// della collezione; altrimenti la casetta.
    /// </summary>
    internal static BuildScene SceneFor(DesignRequest request) =>
        request.AvailableParts is { Count: > 0 } available
            ? new BuildScene([new SceneShape("box", 0, 0, 0, Width: 4, Depth: 2, Height: 2, Color: available[0].ColorName)])
            : DefaultScene;

    private static int UserMessages(DesignRequest request) =>
        request.Conversation.Count(m => m.Role == PlaygroundMessageRole.User);

    private static string TitleFrom(DesignRequest request)
    {
        var idea = request.Conversation.FirstOrDefault(m => m.Role == PlaygroundMessageRole.User)?.Content.Trim();
        if (string.IsNullOrEmpty(idea))
        {
            return LlmBuildDesigner.FallbackTitle;
        }

        return idea.Length <= MaxTitleLength ? idea : idea[..MaxTitleLength].TrimEnd() + "…";
    }

    private static Task<Result<T>> Ok<T>(T value) => Task.FromResult(Result.Success(value));
}
