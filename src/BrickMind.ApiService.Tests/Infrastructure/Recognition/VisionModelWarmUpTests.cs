using BrickMind.ApiService.Infrastructure.Recognition;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace BrickMind.ApiService.Tests.Infrastructure.Recognition;

public class VisionModelWarmUpTests
{
    [Test]
    public async Task RetriesUntilModelAnswers()
    {
        var time = new FakeTimeProvider();
        var chat = new CountingChatClient(failures: 2);
        using var warmUp = new VisionModelWarmUp(chat, time, NullLogger<VisionModelWarmUp>.Instance);

        await warmUp.StartAsync(CancellationToken.None);
        await RunToCompletionAsync(warmUp, time);

        Assert.Multiple(() =>
        {
            Assert.That(chat.Calls, Is.EqualTo(3));
            Assert.That(chat.LastOptions!.MaxOutputTokens, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GivesUpAfterMaxAttempts()
    {
        var time = new FakeTimeProvider();
        var chat = new CountingChatClient(failures: int.MaxValue);
        using var warmUp = new VisionModelWarmUp(chat, time, NullLogger<VisionModelWarmUp>.Instance);

        await warmUp.StartAsync(CancellationToken.None);
        await RunToCompletionAsync(warmUp, time);

        Assert.That(chat.Calls, Is.EqualTo(VisionModelWarmUp.MaxAttempts));
    }

    [Test]
    public async Task StopsWhenTheApplicationShutsDown()
    {
        var time = new FakeTimeProvider();
        var chat = new CountingChatClient(failures: int.MaxValue);
        using var warmUp = new VisionModelWarmUp(chat, time, NullLogger<VisionModelWarmUp>.Instance);

        await warmUp.StartAsync(CancellationToken.None);
        await chat.WaitForCallAsync(1);
        await warmUp.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(warmUp.ExecuteTask!.IsCompletedSuccessfully, Is.True);
            Assert.That(chat.Calls, Is.EqualTo(1));
        });
    }

    /// <summary>
    /// Fa avanzare il tempo finto finché il servizio non termina. Avanzare quando nessun timer è
    /// in attesa è innocuo, quindi non serve sincronizzarsi con il momento esatto del Task.Delay.
    /// </summary>
    private static async Task RunToCompletionAsync(VisionModelWarmUp warmUp, FakeTimeProvider time)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!warmUp.ExecuteTask!.IsCompleted && DateTime.UtcNow < deadline)
        {
            time.Advance(VisionModelWarmUp.RetryDelay);
            await Task.Delay(1);
        }

        await warmUp.ExecuteTask.WaitAsync(TimeSpan.FromSeconds(1));
    }

    private sealed class CountingChatClient(int failures) : IChatClient
    {
        private int _calls;

        public int Calls => _calls;

        public ChatOptions? LastOptions { get; private set; }

        public async Task WaitForCallAsync(int count)
        {
            var timeout = DateTime.UtcNow.AddSeconds(5);
            while (Volatile.Read(ref _calls) < count && DateTime.UtcNow < timeout)
            {
                await Task.Delay(10);
            }
        }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            LastOptions = options;
            return Interlocked.Increment(ref _calls) <= failures
                ? Task.FromException<ChatResponse>(new HttpRequestException("model not found"))
                : Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "OK")));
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
}
