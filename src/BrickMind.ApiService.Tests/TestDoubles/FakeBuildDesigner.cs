using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Tests.TestDoubles;

/// <summary>Progettista programmabile: restituisce in ordine le risposte accodate e registra le richieste.</summary>
public sealed class FakeBuildDesigner : IBuildDesigner
{
    public static readonly DesignDraft Draft = new(
        "Faro", "Un faro a strisce bianche e rosse.", ["Luce in cima"], "8 x 8 bottoncini", 120, ["Red", "White"]);

    public static readonly DesignedModel Model = new(
        "Faro",
        "Faro completo.",
        "Facile",
        new BuildScene([new SceneShape("box", 0, 0, 0, Width: 4, Depth: 2, Height: 5, Color: "Red")]));

    /// <summary>Schizzo 3D allegato di default alle bozze.</summary>
    public static readonly BuildScene Sketch =
        new([new SceneShape("cylinder", 4, 0, 4, Radius: 3, Height: 6, Color: "White")], BaseColor: "Blue");

    /// <summary>Progetto completo come lo produce il motore dal risultato <see cref="FakeBuildEngine.Valid"/>.</summary>
    public static readonly BuildPlan Plan = BuildPlans.Compose(Model, FakeBuildEngine.Valid);

    public Queue<Result<DesignerReply>> Replies { get; } = new();

    public Queue<Result<DraftProposal>> Drafts { get; } = new();

    public Queue<Result<DesignedModel>> Builds { get; } = new();

    public List<DesignRequest> Requests { get; } = [];

    /// <summary>Se impostata, <see cref="BuildAsync"/> la lancia (errori imprevisti).</summary>
    public Exception? BuildException { get; set; }

    /// <summary>
    /// Se impostato, <see cref="ReplyAsync"/> attende che sia completato prima di rispondere: simula un modello lento.
    /// <see cref="ReplyStarted"/> segnala che la richiesta è arrivata.
    /// </summary>
    public TaskCompletionSource? ReplyGate { get; set; }

    /// <summary>Con <c>false</c> il modello lento ignora l'annullamento (risponde comunque all'apertura del cancello).</summary>
    public bool ReplyHonorsCancellation { get; set; } = true;

    public TaskCompletionSource ReplyStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<Result<DesignerReply>> ReplyAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        ReplyStarted.TrySetResult();
        if (ReplyGate is { } gate)
        {
            await (ReplyHonorsCancellation ? gate.Task.WaitAsync(cancellationToken) : gate.Task);
        }

        return Replies.TryDequeue(out var reply)
            ? reply
            : Result.Success(new DesignerReply("Domanda?", false, null, null));
    }

    public Task<Result<DraftProposal>> DraftAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Drafts.TryDequeue(out var draft) ? draft : Result.Success(new DraftProposal(Draft, Sketch)));
    }

    public Task<Result<DesignedModel>> BuildAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (BuildException is not null)
        {
            throw BuildException;
        }

        return Task.FromResult(Builds.TryDequeue(out var model) ? model : Result.Success(Model));
    }
}
