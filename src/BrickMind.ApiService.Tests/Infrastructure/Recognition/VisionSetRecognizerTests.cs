using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.ApiService.Shared;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Infrastructure.Recognition;

public class VisionSetRecognizerTests
{
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0];

    [Test]
    public async Task SendsImageAndPromptAndMapsCandidatesByConfidence()
    {
        var chat = new FakeChatClient(
            """
            {"candidates":[
              {"setNumber":" 10294 ","name":"Titanic","confidence":0.4},
              {"setNumber":"75192","name":"Millennium Falcon","confidence":"0.9"},
              {"setNumber":"","name":"vuoto","confidence":1},
              {"setNumber":"42115","name":null,"confidence":7}
            ],"description":" Una scatola LEGO. "}
            """);
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        var image = chat.Messages.SelectMany(m => m.Contents).OfType<DataContent>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Candidates.Select(c => c.SetNumber), Is.EqualTo(new[] { "42115", "75192", "10294" }));
            Assert.That(result.Value.Candidates[0].Confidence, Is.EqualTo(1), "confidenza limitata a [0, 1]");
            Assert.That(result.Value.Candidates[0].Name, Is.Null);
            Assert.That(result.Value.Description, Is.EqualTo("Una scatola LEGO."));
            Assert.That(image.MediaType, Is.EqualTo("image/jpeg"));
            Assert.That(image.Data.ToArray(), Is.EqualTo(Image));
            Assert.That(chat.Messages[0].Role, Is.EqualTo(ChatRole.System));
            Assert.That(chat.Options!.Temperature, Is.Zero);
            Assert.That(chat.Options.ResponseFormat, Is.InstanceOf<ChatResponseFormatJson>());
        });
    }

    [Test]
    public async Task JsonWrappedInMarkdown_IsParsed()
    {
        var chat = new FakeChatClient("Ecco:\n```json\n{\"candidates\":[{\"setNumber\":\"75192\",\"confidence\":0.8}]}\n```");
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/png", CancellationToken.None);

        Assert.That(result.Value.Candidates.Single().SetNumber, Is.EqualTo("75192"));
    }

    [TestCase("")]
    [TestCase("Non so")]
    [TestCase("{not json}")]
    public async Task UnparseableResponse_ReturnsInvalidResponse(string response)
    {
        var recognizer = new VisionSetRecognizer(new FakeChatClient(response), NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(RecognitionErrors.InvalidResponse));
    }

    [Test]
    public async Task ModelUnreachable_ReturnsUnavailable()
    {
        var chat = new FakeChatClient(new HttpRequestException("connection refused"));
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(RecognitionErrors.Unavailable));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Unavailable));
        });
    }

    [Test]
    public async Task ServiceError_ReturnsUnavailable()
    {
        // Es. 404 "model not found" mentre Ollama sta ancora scaricando il modello, o 401 con chiave errata.
        var chat = new FakeChatClient(new System.ClientModel.ClientResultException("model not found"));
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(RecognitionErrors.Unavailable));
    }

    [Test]
    public async Task ModelTimeout_ReturnsUnavailable()
    {
        // Timeout del client (non annullamento del chiamante): il modello non ha risposto in tempo.
        var chat = new FakeChatClient(new TaskCanceledException("timeout"));
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(RecognitionErrors.Unavailable));
    }

    [Test]
    public void UnexpectedException_IsNotSwallowed()
    {
        var chat = new FakeChatClient(new InvalidOperationException("bug"));
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        Assert.That(() => recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None), Throws.InvalidOperationException);
    }

    [TestCase("{}")]
    [TestCase("{\"candidates\":null,\"description\":\"  \"}")]
    public async Task NothingRecognized_ReturnsEmptyCandidates(string response)
    {
        var recognizer = new VisionSetRecognizer(new FakeChatClient(response), NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Candidates, Is.Empty);
            Assert.That(result.Value.Description, Is.Null);
        });
    }

    [Test]
    public async Task MissingConfidenceAndBlankName_AreNormalized()
    {
        var chat = new FakeChatClient("""{"candidates":[{"setNumber":"75192","name":"  "}]}""");
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.That(result.Value.Candidates.Single(), Is.EqualTo(new RecognizedSet("75192", null, 0)));
    }

    [Test]
    public void CallerCancellation_IsPropagated()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var chat = new FakeChatClient(new TaskCanceledException());
        var recognizer = new VisionSetRecognizer(chat, NullLogger<VisionSetRecognizer>.Instance);

        Assert.That(() => recognizer.RecognizeAsync(Image, "image/jpeg", cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    private sealed class FakeChatClient : IChatClient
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
}
