using System.Collections.Concurrent;
using System.Threading.Channels;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Infrastructure.Playground;

/// <summary>
/// Corsie dei lavori in background: la conversazione (risposte e bozze, brevi) non aspetta in coda
/// dietro alle generazioni dei progetti completi (lunghe).
/// </summary>
public enum PlaygroundJobLane
{
    Conversation,
    Build
}

/// <summary>
/// Code in memoria dei lavori del portale. Lo stato vero è sul progetto (<c>JobState</c>): all'avvio
/// i servizi in background rimettono in coda i lavori interrotti, quindi perdere la coda in un riavvio
/// non perde le richieste. Tiene anche traccia dei lavori in esecuzione, per poterli annullare, e segnala
/// ogni cambiamento (<see cref="NextChange"/>) a chi segue i lavori, che così non deve interrogare
/// a intervalli fissi. Con più istanze dell'API il segnale è locale: chi attende riceve comunque una
/// risposta allo scadere dell'attesa.
/// </summary>
public sealed class PlaygroundJobQueue
{
    private readonly Dictionary<PlaygroundJobLane, Channel<Guid>> _channels = Enum
        .GetValues<PlaygroundJobLane>()
        .ToDictionary(lane => lane, _ => Channel.CreateUnbounded<Guid>()); // (con SingleReader non si può contare la coda)

    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _running = new();

    private readonly ConcurrentDictionary<PlaygroundJobLane, int> _busy = new();

    private TaskCompletionSource _changed = NewSignal();

    /// <summary>Si completa al prossimo cambiamento di un lavoro (leggerlo prima di controllare lo stato).</summary>
    public Task NextChange => Volatile.Read(ref _changed).Task;

    /// <summary>Un lavoro è stato richiesto, iniziato, concluso o annullato.</summary>
    public void NotifyChanged() => Interlocked.Exchange(ref _changed, NewSignal()).TrySetResult();

    /// <summary>La corsia ha lavori in coda o in esecuzione.</summary>
    public bool IsBusy(PlaygroundJobLane lane) =>
        _busy.GetValueOrDefault(lane) > 0 || _channels[lane].Reader.Count > 0;

    /// <summary>
    /// Attende che la conversazione non abbia lavori: il modello locale esegue una richiesta alla volta,
    /// quindi la generazione del progetto completo (lunga) cede il passo alle risposte in chat (brevi)
    /// tra una chiamata al modello e l'altra.
    /// </summary>
    public async Task WaitForConversationAsync(CancellationToken cancellationToken)
    {
        while (IsBusy(PlaygroundJobLane.Conversation))
        {
            await Task.WhenAny(NextChange, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static PlaygroundJobLane LaneOf(PlaygroundJobKind kind) =>
        kind == PlaygroundJobKind.Build ? PlaygroundJobLane.Build : PlaygroundJobLane.Conversation;

    public void Enqueue(Guid projectId, PlaygroundJobKind kind)
    {
        _channels[LaneOf(kind)].Writer.TryWrite(projectId);
        NotifyChanged();
    }

    internal bool TryRead(PlaygroundJobLane lane, out Guid projectId) => _channels[lane].Reader.TryRead(out projectId);

    public IAsyncEnumerable<Guid> ReadAllAsync(PlaygroundJobLane lane, CancellationToken cancellationToken) =>
        _channels[lane].Reader.ReadAllAsync(cancellationToken);

    /// <summary>
    /// Registra il lavoro che sta per essere eseguito: il token si annulla all'arresto del servizio
    /// o quando l'utente annulla il lavoro (<see cref="Cancel"/>).
    /// </summary>
    public RunningJob Start(Guid projectId, CancellationToken stoppingToken, PlaygroundJobLane lane = PlaygroundJobLane.Conversation)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _running[projectId] = source;
        _busy.AddOrUpdate(lane, 1, (_, count) => count + 1);
        return new RunningJob(this, projectId, source, lane);
    }

    /// <summary>Interrompe il lavoro in esecuzione per il progetto, se c'è.</summary>
    public bool Cancel(Guid projectId)
    {
        NotifyChanged();
        if (!_running.TryGetValue(projectId, out var source))
        {
            return false;
        }

        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Appena terminato.
        }

        return true;
    }

    public sealed class RunningJob : IDisposable
    {
        private readonly PlaygroundJobQueue _queue;
        private readonly Guid _projectId;
        private readonly CancellationTokenSource _source;
        private readonly PlaygroundJobLane _lane;

        internal RunningJob(PlaygroundJobQueue queue, Guid projectId, CancellationTokenSource source, PlaygroundJobLane lane)
        {
            _queue = queue;
            _projectId = projectId;
            _source = source;
            _lane = lane;
        }

        public CancellationToken Token => _source.Token;

        public void Dispose()
        {
            _queue._running.TryRemove(new KeyValuePair<Guid, CancellationTokenSource>(_projectId, _source));
            _queue._busy.AddOrUpdate(_lane, 0, (_, count) => Math.Max(0, count - 1));
            _source.Dispose();
            _queue.NotifyChanged();
        }
    }
}
