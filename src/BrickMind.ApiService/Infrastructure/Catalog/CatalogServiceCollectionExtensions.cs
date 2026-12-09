namespace BrickMind.ApiService.Infrastructure.Catalog;

public static class CatalogServiceCollectionExtensions
{
    public static IServiceCollection AddSetCatalog(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(CatalogOptions.SectionName);
        services.Configure<CatalogOptions>(section);

        var provider = section.GetValue(nameof(CatalogOptions.Provider), CatalogProvider.External);
        if (provider == CatalogProvider.Sample)
        {
            services.AddSingleton<SampleSetCatalogSource>();
            services.AddSingleton<ISetCatalogSource>(sp => sp.GetRequiredService<SampleSetCatalogSource>());
            services.AddSingleton<ISetCatalogSearch>(sp => sp.GetRequiredService<SampleSetCatalogSource>());
            services.AddSingleton<ISetPriceSource, SampleSetPriceSource>();
        }
        else
        {
            services.AddHttpClient<RebrickableClient>(c => c.BaseAddress = RebrickableClient.BaseAddress);
            services.AddHttpClient<BricksetClient>(c => c.BaseAddress = BricksetClient.BaseAddress);
            services.AddHttpClient<BrickLinkClient>(c => c.BaseAddress = BrickLinkClient.BaseAddress);
            services.AddMemoryCache();
            services.AddScoped<ISetPriceSource, ExternalSetPriceSource>();
            services.AddScoped<ExternalSetCatalogSource>();
            services.AddScoped<ISetCatalogSource>(sp => sp.GetRequiredService<ExternalSetCatalogSource>());
            services.AddScoped<ISetCatalogSearch>(sp => sp.GetRequiredService<ExternalSetCatalogSource>());
        }

        services.AddScoped<CatalogSetStore>();
        return services;
    }
}
