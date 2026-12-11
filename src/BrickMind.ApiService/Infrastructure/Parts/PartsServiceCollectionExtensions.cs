using BrickMind.ApiService.Infrastructure.Catalog;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace BrickMind.ApiService.Infrastructure.Parts;

public static class PartsServiceCollectionExtensions
{
    /// <summary>Nome della pipeline di resilienza del client delle esportazioni Rebrickable.</summary>
    internal const string DownloadsResilienceName = "rebrickable-downloads";

    /// <summary>Attesa massima della risposta (intestazioni) per ogni tentativo.</summary>
    internal static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Catalogo dei pezzi: sorgente dell'importazione (Rebrickable, o il catalogo di esempio con
    /// <c>Catalog:Provider</c> = <c>Sample</c>), servizio di importazione in background, dati fisici e mercato.
    /// Richiede <see cref="CatalogServiceCollectionExtensions.AddSetCatalog"/> (client dei cataloghi esterni).
    /// </summary>
    public static IServiceCollection AddPartsCatalog(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PartsCatalogOptions>()
            .Bind(configuration.GetSection(PartsCatalogOptions.SectionName))
            .Validate(
                o => o.TryParseSchedule(out _),
                $"{PartsCatalogOptions.SectionName}:{nameof(PartsCatalogOptions.ImportSchedule)} o {nameof(PartsCatalogOptions.ImportTimeZone)} non validi (atteso un cron a 5 campi, es. \"0 4 * * *\", e un fuso IANA, es. \"Europe/Rome\")")
            .Validate(o => o.PhysicalDataDailyLimit >= 0, $"{PartsCatalogOptions.SectionName}:{nameof(PartsCatalogOptions.PhysicalDataDailyLimit)} non può essere negativo")
            .ValidateOnStart();

        var provider = configuration.GetSection(CatalogOptions.SectionName)
            .GetValue(nameof(CatalogOptions.Provider), CatalogProvider.External);

        if (provider == CatalogProvider.Sample)
        {
            services.AddSingleton<IPartsCatalogSource, SamplePartsCatalogSource>();
            services.AddSingleton<IPartPhysicalDataSource, NoPartPhysicalDataSource>();
            services.AddSingleton<IPartMarketSource, NoPartMarketSource>();
        }
        else
        {
            var downloads = configuration.GetSection(PartsCatalogOptions.SectionName)
                .GetValue(nameof(PartsCatalogOptions.DownloadsAddress), new PartsCatalogOptions().DownloadsAddress)!;

            services.AddHttpClient<IPartsCatalogSource, RebrickablePartsCatalogSource>(c =>
                {
                    c.BaseAddress = downloads;
                    // I file si leggono in streaming mentre si elaborano: la durata complessiva è limitata
                    // da RebrickablePartsCatalogSource.LoadTimeout, l'attesa della risposta dalla pipeline sotto.
                    c.Timeout = Timeout.InfiniteTimeSpan;
                })
                .AddDownloadsResilience();
            services.AddScoped<IPartPhysicalDataSource, BrickLinkPartPhysicalDataSource>();
            services.AddScoped<IPartMarketSource, BrickLinkPartMarketSource>();
        }

        services.AddMemoryCache();
        services.AddScoped<PartsCatalogImporter>();
        services.AddScoped<PartPhysicalDataStore>();
        services.AddScoped<PartPhysicalDataImporter>();
        services.AddHostedService<PartsCatalogImportService>();
        return services;
    }

    /// <summary>
    /// Sostituisce la resilienza standard (10 s per tentativo, 30 s in tutto, pensata per le chiamate interattive):
    /// l'importazione gira in background e può permettersi attese e tentativi più lunghi.
    /// </summary>
    internal static IHttpClientBuilder AddDownloadsResilience(this IHttpClientBuilder builder)
    {
#pragma warning disable EXTEXP0001
        builder.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
        builder.AddResilienceHandler(DownloadsResilienceName, pipeline => pipeline
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(5),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true
            })
            .AddTimeout(DownloadTimeout));
        return builder;
    }
}
