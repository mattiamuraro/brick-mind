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
/// i cambiamenti a chi segue i lavori, che così non deve interrogare a intervalli fissi:
/// <list type="bullet">
/// <item><see cref="NextChangeFor"/>: un lavoro dell'utente è stato richiesto, iniziato, concluso o annullato;</item>
/// <item><see cref="NextQueueProgress"/>: un lavoro (di chiunque) è uscito dalla coda o è terminato, quindi
/// la posizione in coda degli altri può essere cambiata;</item>
/// <item><see cref="NextChange"/>: qualunque cambiamento (uso interno dei servizi in background).</item>
/// </list>
/// Così una richiesta in attesa si risveglia solo per ciò che riguarda il suo utente. Con più istanze
/// dell'API i segnali sono locali: chi attende riceve comunque una risposta allo scadere dell'attesa.
/// </summary>
public sealed class PlaygroundJobQueue
{
    private readonly Dictionary<PlaygroundJobLane, Channel<Guid>> _channels = Enum
        .GetValues<PlaygroundJobLane>()
        .ToDictionary(lane => lane, _ => Channel.CreateUnbounded<Guid>()); // (con SingleReader non si può contare la coda)

    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _running = new();

    private readonly ConcurrentDictionary<PlaygroundJobLane, int> _busy = new();

    private TaskCompletionSource _changed = NewSignal();

    private TaskCompletionSource _queueProgress = NewSignal();

    private readonly ConcurrentDictionary<Guid, TaskCompletionSource> _userChanges = new();

    /// <summary>Si completa al prossimo cambiamento di un lavoro (leggerlo prima di controllare lo stato).</summary>
    public Task NextChange => Volatile.Read(ref _changed).Task;

    /// <summary>
    /// Si completa quando un lavoro esce dalla coda, termina o viene annullato: interessa a chi ha lavori
    /// in coda, la cui posizione dipende da quelli degli altri (leggerlo prima di controllare lo stato).
    /// </summary>
    public Task NextQueueProgress => Volatile.Read(ref _queueProgress).Task;

    /// <summary>Si completa al prossimo cambiamento di un lavoro dell'utente (leggerlo prima di controllare lo stato).</summary>
    public Task NextChangeFor(Guid userId) => _userChanges.GetOrAdd(userId, _ => NewSignal()).Task;

    /// <summary>Un lavoro dell'utente è stato richiesto, iniziato, concluso o annullato.</summary>
    /// <param name="queueAdvanced">Il lavoro ha lasciato la coda: anche la posizione degli altri cambia.</param>
    public void NotifyChanged(Guid userId, bool queueAdvanced = false)
    {
        if (_userChanges.TryRemove(userId, out var signal))
        {
            signal.TrySetResult();
        }

        if (queueAdvanced)
        {
            Signal(ref _queueProgress);
        }

        Signal(ref _changed);
    }

    /// <summary>Risveglia tutti quelli che attendono, di qualunque utente.</summary>
    public void NotifyChanged()
    {
        foreach (var userId in _userChanges.Keys)
        {
            if (_userChanges.TryRemove(userId, out var signal))
            {
                signal.TrySetResult();
            }
        }

        Signal(ref _queueProgress);
        Signal(ref _changed);
    }

    private static void Signal(ref TaskCompletionSource signal) =>
        Interlocked.Exchange(ref signal, NewSignal()).TrySetResult();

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

    public void Enqueue(Guid projectId, Guid userId, PlaygroundJobKind kind)
    {
        _channels[LaneOf(kind)].Writer.TryWrite(projectId);
        NotifyChanged(userId);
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

    /// <summary>Interrompe il lavoro in esecuzione per il progetto (dell'utente), se c'è.</summary>
    public bool Cancel(Guid projectId, Guid userId)
    {
        // Annullato in coda o in esecuzione: in ogni caso gli altri avanzano.
        NotifyChanged(userId, queueAdvanced: true);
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
            // Lo stato del progetto (e il suo utente) è già stato segnalato da chi esegue il lavoro:
            // qui si libera la corsia, quindi la coda avanza.
            Signal(ref _queue._queueProgress);
            Signal(ref _queue._changed);
        }
    }
}
