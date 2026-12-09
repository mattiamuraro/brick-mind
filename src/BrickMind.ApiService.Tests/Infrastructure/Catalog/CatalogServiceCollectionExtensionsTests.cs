using BrickMind.ApiService.Infrastructure.Catalog;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class CatalogServiceCollectionExtensionsTests
{
    private static ServiceProvider Build(string? provider)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Catalog:Provider"] = provider })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSetCatalog(configuration);
        return services.BuildServiceProvider();
    }

    [TestCase("Sample", typeof(SampleSetCatalogSource))]
    [TestCase(null, typeof(ExternalSetCatalogSource))]
    [TestCase("External", typeof(ExternalSetCatalogSource))]
    public void LookupAndSearch_AreServedByTheSameSourceInstance(string? provider, Type expected)
    {
        using var provider_ = Build(provider);
        using var scope = provider_.CreateScope();

        var source = scope.ServiceProvider.GetRequiredService<ISetCatalogSource>();
        var search = scope.ServiceProvider.GetRequiredService<ISetCatalogSearch>();

        Assert.Multiple(() =>
        {
            Assert.That(source, Is.InstanceOf(expected));
            Assert.That(search, Is.SameAs(source));
        });
    }

    [TestCase("Sample", typeof(SampleSetPriceSource))]
    [TestCase(null, typeof(ExternalSetPriceSource))]
    public void PriceSource_DependsOnProvider(string? provider, Type expected)
    {
        using var provider_ = Build(provider);
        using var scope = provider_.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<ISetPriceSource>(), Is.InstanceOf(expected));
    }
}
