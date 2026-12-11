using Microsoft.Extensions.AI;

namespace BrickMind.ApiService.Tests.Infrastructure.Recognition;

/// <summary>Client del modello fittizio: restituisce una risposta fissa (o un errore) e registra la richiesta.</summary>
internal sealed class FakeChatClient : IChatClient
{
    private readonly string? _response;
    private readonly Exception? _exception;

    public FakeChatClient(string response) => _response = response;

    public FakeChatClient(Exception exception) => _exception = exception;

    public IList<ChatMessage> Messages { get; private set; } = [];

    public ChatOptions? Options { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Messages = messages.ToList();
        Options = options;
        return _exception is not null
            ? Task.FromException<ChatResponse>(_exception)
            : Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, _response)));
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
