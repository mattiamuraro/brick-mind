using Aspire.Hosting;

// Namespace distinto da BrickMind.IntegrationTests: questi test ispezionano solo il modello
// dell'AppHost (nessun container avviato), quindi non devono attivare AspireAppFixture.
namespace BrickMind.AppHostModel.Tests;

/// <summary>
/// Configurazione delle risorse di riconoscimento da foto in base a "Recognition:*".
/// Il Playground usa il progettista fittizio, così il container Ollama dipende solo dal riconoscimento.
/// </summary>
public class RecognitionResourcesTests
{
    private static async Task<IDistributedApplicationTestingBuilder> CreateAsync(params string[] args) =>
        await DistributedApplicationTestingBuilder.CreateAsync<Projects.BrickMind_AppHost>(
            ["Catalog:Provider=Sample", "Playground:Provider=Sample", .. args]);

    private static async Task<Dictionary<string, string>> ApiEnvironmentAsync(IDistributedApplicationTestingBuilder appHost)
    {
        var api = appHost.Resources.OfType<IResourceWithEnvironment>().Single(r => r.Name == "apiservice");
        // In modalità publish le espressioni (endpoint, connection string) diventano segnaposto:
        // non servono porte allocate né container avviati.
        return await api.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);
    }

    [Test]
    public async Task Default_RunsOllamaLocallyWithPersistentModelVolumeAndGpu()
    {
        await using var appHost = await CreateAsync();

        var ollama = appHost.Resources.OfType<ContainerResource>().Single(r => r.Name == "ollama");
        var vision = appHost.Resources.Single(r => r.Name == "vision");
        var environment = await ApiEnvironmentAsync(appHost);
        var ollamaEnvironment = await ollama.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);

        Assert.Multiple(() =>
        {
            Assert.That(ollama.Annotations.OfType<ContainerImageAnnotation>().Single().Tag, Is.EqualTo("0.40.21"));
            Assert.That(
                ollama.Annotations.OfType<ContainerMountAnnotation>().Select(m => m.Source),
                Does.Contain("brickmind-ollama-data"));
            Assert.That(ollama.Annotations.OfType<ContainerLifetimeAnnotation>().Single().Lifetime,
                Is.EqualTo(ContainerLifetime.Persistent));
            Assert.That(ollama.Annotations.OfType<ContainerRuntimeArgsCallbackAnnotation>(), Is.Not.Empty, "GPU");
            Assert.That(ollamaEnvironment["OLLAMA_KEEP_ALIVE"], Is.EqualTo("30m"));
            Assert.That(ollamaEnvironment["OLLAMA_CONTEXT_LENGTH"], Is.EqualTo("16384"), "il contesto predefinito (4096) non basta al Playground");
            Assert.That(((IResourceWithParent)vision).Parent, Is.SameAs(ollama));
            Assert.That(environment["Recognition__Provider"], Is.EqualTo("Ollama"));
            Assert.That(environment["Recognition__WarmUp"], Is.EqualTo("true"));
            Assert.That(environment, Does.ContainKey("ConnectionStrings__vision"));
        });
    }

    [Test]
    public async Task Default_UsesQwenVisionModel()
    {
        await using var appHost = await CreateAsync();

        var connectionString = appHost.Resources.OfType<IResourceWithConnectionString>().Single(r => r.Name == "vision")
            .ConnectionStringExpression.ValueExpression;

        Assert.That(connectionString, Does.Contain("Model=qwen3-vl:4b-instruct"));
    }

    [Test]
    public async Task ModelGpuAndKeepAlive_AreConfigurable()
    {
        await using var appHost = await CreateAsync(
            "Recognition:Model=gemma3:4b", "Recognition:UseGpu=false", "Recognition:KeepAlive=5m");

        var ollama = appHost.Resources.OfType<ContainerResource>().Single(r => r.Name == "ollama");
        var connectionString = appHost.Resources.OfType<IResourceWithConnectionString>().Single(r => r.Name == "vision")
            .ConnectionStringExpression.ValueExpression;
        var ollamaEnvironment = await ollama.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);

        Assert.Multiple(() =>
        {
            Assert.That(connectionString, Does.Contain("Model=gemma3:4b"));
            Assert.That(ollama.Annotations.OfType<ContainerRuntimeArgsCallbackAnnotation>(), Is.Empty, "niente GPU");
            Assert.That(ollamaEnvironment["OLLAMA_KEEP_ALIVE"], Is.EqualTo("5m"));
        });
    }

    [Test]
    public async Task OpenAI_UsesExternalConnectionStringWithoutContainers()
    {
        await using var appHost = await CreateAsync("Recognition:Provider=OpenAI");

        var environment = await ApiEnvironmentAsync(appHost);

        Assert.Multiple(() =>
        {
            Assert.That(appHost.Resources.Any(r => r.Name == "ollama"), Is.False);
            Assert.That(appHost.Resources.Single(r => r.Name == "vision"), Is.InstanceOf<IResourceWithConnectionString>());
            Assert.That(environment["Recognition__Provider"], Is.EqualTo("OpenAI"));
            Assert.That(environment, Does.ContainKey("ConnectionStrings__vision"));
            Assert.That(environment, Does.Not.ContainKey("Recognition__WarmUp"));
        });
    }

    [TestCase("Sample")]
    [TestCase("Disabled")]
    public async Task WithoutModel_NoOllamaAndNoConnectionString(string provider)
    {
        await using var appHost = await CreateAsync($"Recognition:Provider={provider}");

        var environment = await ApiEnvironmentAsync(appHost);

        Assert.Multiple(() =>
        {
            Assert.That(appHost.Resources.Any(r => r.Name is "ollama" or "vision"), Is.False);
            Assert.That(environment["Recognition__Provider"], Is.EqualTo(provider));
            Assert.That(environment, Does.Not.ContainKey("ConnectionStrings__vision"));
        });
    }
}
