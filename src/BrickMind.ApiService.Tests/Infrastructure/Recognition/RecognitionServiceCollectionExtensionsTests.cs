using BrickMind.ApiService.Infrastructure.Recognition;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Infrastructure.Recognition;

public class RecognitionServiceCollectionExtensionsTests
{
    private const string OllamaConnection = "Endpoint=http://localhost:11434;Model=qwen3-vl:4b-instruct";

    private static ServiceProvider Build(params (string Key, string? Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => s.Value))
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSetRecognition(configuration);
        return services.BuildServiceProvider();
    }

    [Test]
    public void NoConfiguration_IsDisabled()
    {
        using var provider = Build();

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<ISetRecognizer>(), Is.InstanceOf<DisabledSetRecognizer>());
            Assert.That(provider.GetRequiredService<IPartRecognizer>(), Is.InstanceOf<DisabledPartRecognizer>());
        });
    }

    [Test]
    public void Sample_UsesSampleRecognizer()
    {
        using var provider = Build(("Recognition:Provider", "Sample"));

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<ISetRecognizer>(), Is.InstanceOf<SampleSetRecognizer>());
            Assert.That(provider.GetRequiredService<IPartRecognizer>(), Is.InstanceOf<SamplePartRecognizer>());
        });
    }

    [TestCase("Ollama")]
    [TestCase("OpenAI")]
    public void ModelProviderWithoutConnectionString_FallsBackToDisabled(string providerName)
    {
        using var provider = Build(("Recognition:Provider", providerName));

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<ISetRecognizer>(), Is.InstanceOf<DisabledSetRecognizer>());
            Assert.That(provider.GetService<IChatClient>(), Is.Null);
        });
    }

    [TestCase("Ollama", OllamaConnection)]
    [TestCase("OpenAI", "Model=gpt-x;Key=k")]
    public void ModelProviderWithConnectionString_UsesVisionRecognizer(string providerName, string connectionString)
    {
        using var provider = Build(
            ("Recognition:Provider", providerName),
            ("ConnectionStrings:vision", connectionString));

        Assert.Multiple(() =>
        {
            Assert.That(provider.GetRequiredService<ISetRecognizer>(), Is.InstanceOf<VisionSetRecognizer>());
            Assert.That(provider.GetRequiredService<IPartRecognizer>(), Is.InstanceOf<VisionPartRecognizer>());
            Assert.That(provider.GetRequiredService<IChatClient>(), Is.Not.Null);
            Assert.That(provider.GetServices<IHostedService>(), Is.Empty, "warm-up disattivato di default");
        });
    }

    [Test]
    public void WarmUp_RegistersHostedService()
    {
        using var provider = Build(
            ("Recognition:Provider", "Ollama"),
            ("Recognition:WarmUp", "true"),
            ("ConnectionStrings:vision", OllamaConnection));

        Assert.That(provider.GetServices<IHostedService>().Single(), Is.InstanceOf<VisionModelWarmUp>());
    }

    [Test]
    public void WarmUp_WithoutModel_IsNotRegistered()
    {
        using var provider = Build(("Recognition:Provider", "Sample"), ("Recognition:WarmUp", "true"));

        Assert.That(provider.GetServices<IHostedService>(), Is.Empty);
    }

    [Test]
    public void Options_AreBoundFromConfiguration()
    {
        using var provider = Build(
            ("Recognition:Provider", "Sample"),
            ("Recognition:MaxCandidates", "5"),
            ("Recognition:Timeout", "00:00:30"));

        var options = provider.GetRequiredService<IOptions<RecognitionOptions>>().Value;

        Assert.Multiple(() =>
        {
            Assert.That(options.MaxCandidates, Is.EqualTo(5));
            Assert.That(options.Timeout, Is.EqualTo(TimeSpan.FromSeconds(30)));
        });
    }

    [Test]
    public void Defaults_AreSuitableForLocalModels()
    {
        var options = new RecognitionOptions();

        Assert.Multiple(() =>
        {
            Assert.That(options.Provider, Is.EqualTo(RecognitionProvider.Disabled));
            Assert.That(options.Timeout, Is.GreaterThanOrEqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(options.MaxCandidates, Is.EqualTo(3));
            Assert.That(options.WarmUp, Is.False);
        });
    }
}
