using Microsoft.Extensions.AI;

namespace BrickMind.ApiService.Tests.TestDoubles;

/// <summary>Client del modello che risponde con il testo indicato (o fallisce) e registra l'ultima richiesta.</summary>
public sealed class ScriptedChatClient : IChatClient
{
    private readonly Queue<object> _responses;

    /// <param name="responses">Testi di risposta, risposte complete o eccezioni, restituiti in ordine (l'ultimo si ripete).</param>
    public ScriptedChatClient(params object[] responses) => _responses = new Queue<object>(responses);

    public IList<ChatMessage> Messages { get; private set; } = [];

    public ChatOptions? Options { get; private set; }

    public int Calls { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        Messages = messages.ToList();
        Options = options;

        var next = _responses.Count > 1 ? _responses.Dequeue() : _responses.Peek();
        return next switch
        {
            Exception exception => Task.FromException<ChatResponse>(exception),
            ChatResponse response => Task.FromResult(response),
            _ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, (string)next)))
        };
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
