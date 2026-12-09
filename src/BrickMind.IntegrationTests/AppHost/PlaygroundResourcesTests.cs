using Aspire.Hosting;
using Aspire.Hosting.Python;

// Namespace distinto da BrickMind.IntegrationTests: questi test ispezionano solo il modello
// dell'AppHost (nessun container avviato), quindi non devono attivare AspireAppFixture.
namespace BrickMind.AppHostModel.Tests;

/// <summary>Configurazione delle risorse del Playground in base a "Playground:*".</summary>
public class PlaygroundResourcesTests
{
    private static async Task<IDistributedApplicationTestingBuilder> CreateAsync(params string[] args) =>
        await DistributedApplicationTestingBuilder.CreateAsync<Projects.BrickMind_AppHost>(
            ["Catalog:Provider=Sample", .. args]);

    private static async Task<Dictionary<string, string>> ApiEnvironmentAsync(IDistributedApplicationTestingBuilder appHost)
    {
        var api = appHost.Resources.OfType<IResourceWithEnvironment>().Single(r => r.Name == "apiservice");
        return await api.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);
    }

    private static string ConnectionString(IDistributedApplicationTestingBuilder appHost, string name) =>
        appHost.Resources.OfType<IResourceWithConnectionString>().Single(r => r.Name == name)
            .ConnectionStringExpression.ValueExpression;

    [Test]
    public async Task Default_UsesLocalTextModelOnOllama()
    {
        await using var appHost = await CreateAsync("Recognition:Provider=Sample");

        var ollama = appHost.Resources.OfType<ContainerResource>().Single(r => r.Name == "ollama");
        var designer = appHost.Resources.Single(r => r.Name == "designer");
        var environment = await ApiEnvironmentAsync(appHost);

        Assert.Multiple(() =>
        {
            Assert.That(((IResourceWithParent)designer).Parent, Is.SameAs(ollama));
            Assert.That(ConnectionString(appHost, "designer"), Does.Contain("Model=qwen3:4b-instruct"));
            Assert.That(environment["Playground__Provider"], Is.EqualTo("Ollama"));
            Assert.That(environment, Does.ContainKey("ConnectionStrings__designer"));
            Assert.That(appHost.Resources.Any(r => r.Name == "vision"), Is.False);
        });
    }

    [TestCase("Ollama")]
    [TestCase("OpenAI")]
    [TestCase("Sample")]
    public async Task Enabled_AddsPythonBuildEngineReferencedByTheApi(string provider)
    {
        await using var appHost = await CreateAsync("Recognition:Provider=Sample", $"Playground:Provider={provider}");

        var engine = appHost.Resources.OfType<UvicornAppResource>().Single(r => r.Name == "buildengine");
        var environment = await ApiEnvironmentAsync(appHost);

        Assert.Multiple(() =>
        {
            Assert.That(engine.WorkingDirectory, Does.EndWith("BrickMind.BuildEngine"));
            Assert.That(engine.Annotations.OfType<HealthCheckAnnotation>(), Is.Not.Empty);
            Assert.That(environment.Keys, Has.Some.StartsWith("services__buildengine__http"));
        });
    }

    [Test]
    public async Task Disabled_HasNoBuildEngine()
    {
        await using var appHost = await CreateAsync("Recognition:Provider=Sample", "Playground:Provider=Disabled");

        var environment = await ApiEnvironmentAsync(appHost);

        Assert.Multiple(() =>
        {
            Assert.That(appHost.Resources.Any(r => r.Name == "buildengine"), Is.False);
            Assert.That(environment.Keys, Has.None.StartsWith("services__buildengine"));
        });
    }

    [Test]
    public async Task RecognitionAndPlaygroundOnOllama_ShareOneContainer()
    {
        await using var appHost = await CreateAsync("Playground:Model=llama3.1:8b");

        var ollama = appHost.Resources.OfType<ContainerResource>().Single(r => r.Name == "ollama");
        var models = appHost.Resources.OfType<IResourceWithParent>().Where(r => r.Parent == ollama).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(models.Select(m => m.Name), Is.EquivalentTo(new[] { "vision", "designer" }));
            Assert.That(ConnectionString(appHost, "designer"), Does.Contain("Model=llama3.1:8b"));
        });
    }

    [Test]
    public async Task OpenAI_UsesExternalConnectionString()
    {
        await using var appHost = await CreateAsync("Recognition:Provider=Sample", "Playground:Provider=OpenAI");

        var environment = await ApiEnvironmentAsync(appHost);

        Assert.Multiple(() =>
        {
            Assert.That(appHost.Resources.Any(r => r.Name == "ollama"), Is.False);
            Assert.That(appHost.Resources.Single(r => r.Name == "designer"), Is.InstanceOf<IResourceWithConnectionString>());
            Assert.That(environment["Playground__Provider"], Is.EqualTo("OpenAI"));
            Assert.That(environment, Does.ContainKey("ConnectionStrings__designer"));
        });
    }

    [TestCase("Sample")]
    [TestCase("Disabled")]
    public async Task WithoutModel_NoDesignerResource(string provider)
    {
        await using var appHost = await CreateAsync("Recognition:Provider=Sample", $"Playground:Provider={provider}");

        var environment = await ApiEnvironmentAsync(appHost);

        Assert.Multiple(() =>
        {
            Assert.That(appHost.Resources.Any(r => r.Name is "ollama" or "designer"), Is.False);
            Assert.That(environment["Playground__Provider"], Is.EqualTo(provider));
            Assert.That(environment, Does.Not.ContainKey("ConnectionStrings__designer"));
        });
    }
}
