using System.ClientModel.Primitives;
using System.Text;
using System.Text.Json.Nodes;
using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.AI;

namespace BrickMind.ApiService.Tests.Infrastructure.Recognition;

public class MaxTokensCompatibilityPolicyTests
{
    private const string Completion =
        """
        {"id":"1","object":"chat.completion","created":1,"model":"m","choices":[{"index":0,
        "message":{"role":"assistant","content":"ok"},"finish_reason":"stop"}],
        "usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}
        """;

    private static async Task<JsonObject> SentBodyAsync(string endpoint)
    {
        string? body = null;
        var handler = new StubHttpMessageHandler().Respond(endpoint, request =>
        {
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(Completion, Encoding.UTF8, "application/json")
            };
        });
        var chat = RecognitionServiceCollectionExtensions.CreateChatClient(
            new VisionModelConnection(new Uri(endpoint), "m", null),
            TimeSpan.FromSeconds(30),
            "test",
            new HttpClientPipelineTransport(new HttpClient(handler)));

        await chat.GetResponseAsync("ciao", new ChatOptions { MaxOutputTokens = 123 });

        return JsonNode.Parse(body!)!.AsObject();
    }

    [Test]
    public async Task LocalServers_ReceiveTheLimitAlsoAsMaxTokens()
    {
        // Ollama ignora max_completion_tokens: senza max_tokens un modello che gira a vuoto non si ferma più.
        var body = await SentBodyAsync("http://localhost:11434/v1/");

        Assert.Multiple(() =>
        {
            Assert.That(body["max_tokens"]?.GetValue<int>(), Is.EqualTo(123));
            Assert.That(body["max_completion_tokens"]?.GetValue<int>(), Is.EqualTo(123));
        });
    }

    [Test]
    public async Task OpenAI_KeepsOnlyTheNewParameter()
    {
        var body = await SentBodyAsync("https://api.openai.com/v1/");

        Assert.That(body.ContainsKey("max_tokens"), Is.False);
    }

    [TestCase("""{"model":"m"}""")]
    [TestCase("""{"model":"m","max_completion_tokens":5,"max_tokens":7}""")]
    [TestCase("not json")]
    public void BodiesWithoutTheNewParameterOrWithBoth_AreLeftAlone(string body) =>
        Assert.That(MaxTokensCompatibilityPolicy.TryAddMaxTokens(Encoding.UTF8.GetBytes(body), out _), Is.False);
}
