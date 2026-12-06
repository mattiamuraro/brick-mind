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
            services.AddSingleton<ISetCatalogSource, SampleSetCatalogSource>();
        }
        else
        {
            services.AddHttpClient<RebrickableClient>(c => c.BaseAddress = RebrickableClient.BaseAddress);
            services.AddHttpClient<BricksetClient>(c => c.BaseAddress = BricksetClient.BaseAddress);
            services.AddScoped<ISetCatalogSource, ExternalSetCatalogSource>();
        }

        services.AddScoped<CatalogSetStore>();
        return services;
    }
}
