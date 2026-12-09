using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Infrastructure.Recognition;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground;

public class PlaygroundServiceCollectionExtensionsTests
{
    private const string OllamaConnection = "Endpoint=http://localhost:11434;Model=qwen3:4b-instruct";

    private static ServiceProvider Build(params (string Key, string? Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => s.Value))
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPlayground(configuration);
        return services.BuildServiceProvider();
    }

    [Test]
    public void NoConfiguration_IsDisabled()
    {
        using var provider = Build();

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<IBuildDesigner>(), Is.InstanceOf<DisabledBuildDesigner>());
            Assert.That(provider.GetRequiredService<IOptions<PlaygroundOptions>>().Value.Provider, Is.EqualTo(PlaygroundProvider.Disabled));
        });
    }

    [Test]
    public void Sample_UsesSampleDesigner()
    {
        using var provider = Build(("Playground:Provider", "Sample"));

        Assert.That(provider.GetRequiredService<IBuildDesigner>(), Is.InstanceOf<SampleBuildDesigner>());
    }

    [Test]
    public void RegistersPartInventoryAsScoped()
    {
        var services = new ServiceCollection().AddPlayground(new ConfigurationBuilder().Build());

        Assert.That(services.Single(d => d.ServiceType == typeof(PartInventory)).Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
    }

    [Test]
    public void RegistersBuildEngineClientWithServiceDiscoveryAddress()
    {
        using var provider = Build(("Playground:Provider", "Sample"));

        var engine = provider.GetRequiredService<IBuildEngine>();
        var client = (HttpClient)typeof(BuildEngineClient)
            .GetField("<httpClient>P", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(engine)!;

        Assert.Multiple(() =>
        {
            Assert.That(engine, Is.InstanceOf<BuildEngineClient>());
            Assert.That(client.BaseAddress, Is.EqualTo(new Uri("https+http://buildengine")));
        });
    }

    [TestCase("Ollama")]
    [TestCase("OpenAI")]
    public void ModelProviderWithoutConnectionString_FallsBackToDisabled(string providerName)
    {
        using var provider = Build(("Playground:Provider", providerName));

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<IBuildDesigner>(), Is.InstanceOf<DisabledBuildDesigner>());
            Assert.That(provider.GetKeyedService<IChatClient>(PlaygroundOptions.ConnectionStringName), Is.Null);
        });
    }

    [TestCase("Ollama", OllamaConnection)]
    [TestCase("OpenAI", "Model=gpt-x;Key=k")]
    public void ModelProviderWithConnectionString_UsesKeyedChatClient(string providerName, string connectionString)
    {
        using var provider = Build(
            ("Playground:Provider", providerName),
            ("ConnectionStrings:designer", connectionString));

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<IBuildDesigner>(), Is.InstanceOf<LlmBuildDesigner>());
            Assert.That(provider.GetRequiredKeyedService<IChatClient>(PlaygroundOptions.ConnectionStringName), Is.Not.Null);
            Assert.That(provider.GetService<IChatClient>(), Is.Null, "non interferisce con il client del riconoscimento");
        });
    }

    [Test]
    public void CoexistsWithRecognitionClient()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Recognition:Provider"] = "Ollama",
                ["ConnectionStrings:vision"] = "Endpoint=http://localhost:11434;Model=qwen3-vl:4b-instruct",
                ["Playground:Provider"] = "Ollama",
                ["ConnectionStrings:designer"] = OllamaConnection
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSetRecognition(configuration);
        services.AddPlayground(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<ISetRecognizer>(), Is.InstanceOf<VisionSetRecognizer>());
            Assert.That(provider.GetRequiredService<IBuildDesigner>(), Is.InstanceOf<LlmBuildDesigner>());
            Assert.That(
                provider.GetRequiredKeyedService<IChatClient>(PlaygroundOptions.ConnectionStringName),
                Is.Not.SameAs(provider.GetRequiredService<IChatClient>()));
        });
    }

    [Test]
    public void Options_AreBoundFromConfiguration()
    {
        using var provider = Build(
            ("Playground:Provider", "Sample"),
            ("Playground:Timeout", "00:02:00"),
            ("Playground:MaxDesignAttempts", "5"),
            ("Playground:MaxInventoryLines", "50"));

        var options = provider.GetRequiredService<IOptions<PlaygroundOptions>>().Value;

        Assert.Multiple(() =>
        {
            Assert.That(options.Timeout, Is.EqualTo(TimeSpan.FromMinutes(2)));
            Assert.That(options.MaxDesignAttempts, Is.EqualTo(5));
            Assert.That(options.MaxInventoryLines, Is.EqualTo(50));
        });
    }

    [Test]
    public void Defaults_AreSuitableForLocalModels()
    {
        var options = new PlaygroundOptions();

        Assert.Multiple(() =>
        {
            Assert.That(options.Timeout, Is.GreaterThanOrEqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(options.MaxHistoryMessages, Is.GreaterThan(0));
            Assert.That(options.MaxBuildOutputTokens, Is.GreaterThanOrEqualTo(4000));
        });
    }
}
