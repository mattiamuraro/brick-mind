using Aspire.Hosting;
using Microsoft.Extensions.Logging;

namespace BrickMind.IntegrationTests;

/// <summary>
/// Avvia una sola volta l'intero AppHost (SQL Server, API, motore di costruzione Python, frontend Angular) per tutti i test.
/// SQL Server gira in un container effimero, senza volume e senza lifetime persistente,
/// così i test non toccano il database di sviluppo.
/// </summary>
[SetUpFixture]
public sealed class AspireAppFixture
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(10);

    public static DistributedApplication App { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartAppAsync()
    {
        using var cts = new CancellationTokenSource(StartupTimeout);
        var ct = cts.Token;

        // Catalogo dei set in memoria, riconoscitore e progettista fittizi: i test non chiamano Rebrickable/Brickset,
        // non richiedono chiavi API e non avviano il container Ollama. Limiti d'uso spenti: i test registrano
        // molti utenti dallo stesso indirizzo in pochi secondi.
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.BrickMind_AppHost>(
            [
                "Catalog:Provider=Sample", "Recognition:Provider=Sample", "Playground:Provider=Sample",
                "RateLimiting:Enabled=false", "Playground:MaxActiveJobsPerUser=0"
            ],
            ct);

        appHost.Services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Information);
            logging.AddFilter("Aspire.", LogLevel.Warning);
        });

        MakeSqlServerEphemeral(appHost);

        App = await appHost.BuildAsync(ct);
        await App.StartAsync(ct);

        await App.ResourceNotifications.WaitForResourceHealthyAsync("apiservice", ct);
        await App.ResourceNotifications.WaitForResourceHealthyAsync("web", ct);
        // Motore di costruzione Python: al primo avvio Aspire crea il virtual environment e installa le dipendenze.
        await App.ResourceNotifications.WaitForResourceHealthyAsync("buildengine", ct);
    }

    [OneTimeTearDown]
    public async Task StopAppAsync()
    {
        if (App is not null)
        {
            await App.DisposeAsync();
        }
    }

    private static void MakeSqlServerEphemeral(IDistributedApplicationTestingBuilder appHost)
    {
        foreach (var sql in appHost.Resources.OfType<SqlServerServerResource>().ToList())
        {
            // Niente volume dati: database pulito a ogni esecuzione.
            foreach (var mount in sql.Annotations.OfType<ContainerMountAnnotation>().ToList())
            {
                sql.Annotations.Remove(mount);
            }

            // Lifetime di sessione: container distinto da quello di sviluppo e rimosso a fine test.
            appHost.CreateResourceBuilder(sql).WithLifetime(ContainerLifetime.Session);
        }
    }

    /// <summary>
    /// Client verso l'API con un proprio <see cref="CookieContainer"/>: ogni test simula un browser distinto.
    /// </summary>
    public static HttpClient CreateApiClient() => CreateClient("apiservice", "https", useCookies: true);

    /// <summary>
    /// Client verso il dev server Angular (le chiamate /api passano dal proxy).
    /// I cookie vanno gestiti manualmente tramite header.
    /// </summary>
    public static HttpClient CreateWebClient() => CreateClient("web", "http", useCookies: false);

    private static HttpClient CreateClient(string resource, string endpoint, bool useCookies)
    {
        var handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = useCookies,
            AllowAutoRedirect = false,
            // Il certificato di sviluppo ASP.NET Core potrebbe non essere attendibile sulla macchina di CI.
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };

        return new HttpClient(handler)
        {
            BaseAddress = App.GetEndpoint(resource, endpoint),
            Timeout = TimeSpan.FromSeconds(60)
        };
    }
}
