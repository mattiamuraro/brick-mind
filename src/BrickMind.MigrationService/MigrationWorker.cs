using System.Diagnostics;
using BrickMind.Data;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.MigrationService;

/// <summary>
/// Applica le migration EF Core in sospeso e poi termina il processo.
/// Nell'AppHost l'API usa <c>WaitForCompletion</c>: parte solo se questo worker esce con codice 0.
/// </summary>
public sealed class MigrationWorker(
    IServiceProvider serviceProvider,
    IHostApplicationLifetime lifetime,
    ILogger<MigrationWorker> logger) : BackgroundService
{
    // Stesso nome dell'applicazione: ServiceDefaults registra questa sorgente in OpenTelemetry.
    public const string ActivitySourceName = "BrickMind.MigrationService";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var activity = ActivitySource.StartActivity("Migrating database", ActivityKind.Client);

        try
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await MigrateAsync(dbContext, stoppingToken);
        }
        catch (Exception ex)
        {
            activity?.AddException(ex);
            activity?.SetStatus(ActivityStatusCode.Error);
            logger.LogError(ex, "Migrazione del database fallita");

            // Codice di uscita != 0: Aspire segna la risorsa come fallita e l'API non parte.
            Environment.ExitCode = 1;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    private async Task MigrateAsync(AppDbContext dbContext, CancellationToken cancellationToken)
    {
        // La strategia di retry configurata da Aspire gestisce gli errori transitori di SQL Server.
        var strategy = dbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            var pending = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();

            if (pending.Count == 0)
            {
                logger.LogInformation("Database già aggiornato, nessuna migration da applicare");
                return;
            }

            logger.LogInformation("Applicazione di {Count} migration: {Migrations}", pending.Count, string.Join(", ", pending));
            await dbContext.Database.MigrateAsync(cancellationToken);
            logger.LogInformation("Migration applicate correttamente");
        });
    }
}
