using BrickMind.ApiService.Infrastructure.Ai;

namespace BrickMind.ApiService.Tests.Infrastructure.Ai;

public class ModelConnectionTests
{
    [TestCase("Endpoint=http://localhost:11434;Model=qwen3-vl:4b-instruct", "http://localhost:11434/v1")]
    [TestCase("Endpoint=http://localhost:11434/;Model=qwen3-vl:4b-instruct", "http://localhost:11434/v1")]
    [TestCase("Endpoint=http://ollama:11434/v1;Model=qwen3-vl:4b-instruct", "http://ollama:11434/v1")]
    public void Ollama_AppendsOpenAICompatiblePath(string connectionString, string expectedEndpoint)
    {
        var parsed = ModelConnection.TryParse(connectionString, ModelServer.Ollama, out var connection);

        Assert.Multiple(() =>
        {
            Assert.That(parsed, Is.True);
            Assert.That(connection!.Endpoint.ToString().TrimEnd('/'), Is.EqualTo(expectedEndpoint));
            Assert.That(connection.Model, Is.EqualTo("qwen3-vl:4b-instruct"));
            Assert.That(connection.Key, Is.Null);
        });
    }

    [Test]
    public void OpenAI_KeepsEndpointAndReadsKey()
    {
        var parsed = ModelConnection.TryParse(
            "Endpoint=https://openrouter.ai/api/v1;Model=vendor/model;Key=secret",
            ModelServer.OpenAI,
            out var connection);

        Assert.Multiple(() =>
        {
            Assert.That(parsed, Is.True);
            Assert.That(connection!.Endpoint, Is.EqualTo(new Uri("https://openrouter.ai/api/v1")));
            Assert.That(connection.Model, Is.EqualTo("vendor/model"));
            Assert.That(connection.Key, Is.EqualTo("secret"));
        });
    }

    [Test]
    public void OpenAI_WithoutEndpoint_UsesOfficialService()
    {
        var parsed = ModelConnection.TryParse("Model=gpt-x;Key=k", ModelServer.OpenAI, out var connection);

        Assert.Multiple(() =>
        {
            Assert.That(parsed, Is.True);
            Assert.That(connection!.Endpoint, Is.EqualTo(new Uri("https://api.openai.com/v1")));
        });
    }

    [TestCase("Endpoint=https://x.example/v1;Model=m;ApiKey=k1", "k1")]
    [TestCase("Endpoint=https://x.example/v1;Model=m;AccessKey=k2", "k2")]
    [TestCase("endpoint=https://x.example/v1;model=m;key=k3", "k3")]
    public void KeyAliasesAndCaseInsensitiveKeys_AreSupported(string connectionString, string expectedKey)
    {
        ModelConnection.TryParse(connectionString, ModelServer.OpenAI, out var connection);

        Assert.That(connection!.Key, Is.EqualTo(expectedKey));
    }

    [Test]
    public void Deployment_IsAcceptedAsModelName()
    {
        // Formato delle connection string Azure OpenAI.
        ModelConnection.TryParse("Endpoint=https://x.example/openai/v1;Deployment=vision;Key=k", ModelServer.OpenAI, out var connection);

        Assert.That(connection!.Model, Is.EqualTo("vision"));
    }

    [Test]
    public void OpenAI_DoesNotAppendV1()
    {
        ModelConnection.TryParse("Endpoint=https://x.example/custom;Model=m", ModelServer.OpenAI, out var connection);

        Assert.That(connection!.Endpoint, Is.EqualTo(new Uri("https://x.example/custom")));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Endpoint=http://localhost:11434")]
    [TestCase("Model=qwen3-vl:4b-instruct")]
    [TestCase("Endpoint=not a uri;Model=m")]
    public void Ollama_IncompleteConnectionString_IsRejected(string? connectionString)
    {
        Assert.That(ModelConnection.TryParse(connectionString, ModelServer.Ollama, out _), Is.False);
    }
}
