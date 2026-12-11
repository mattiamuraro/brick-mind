using Cronos;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>
/// Servizio in background che mantiene aggiornato il catalogo dei pezzi. Importa sempre all'avvio dell'applicazione
/// (dopo <see cref="PartsCatalogOptions.StartupDelay"/>) e poi secondo la pianificazione cron
/// <see cref="PartsCatalogOptions.ImportSchedule"/>: se la sorgente non è cambiata non scarica nulla. Dopo un errore
/// riprova a <see cref="PartsCatalogOptions.RetryInterval"/>, se arriva prima della prossima esecuzione pianificata.
/// Dopo ogni importazione del catalogo importa una parte di peso e misure (<see cref="PartPhysicalDataImporter"/>).
/// </summary>
public sealed class PartsCatalogImportService(
    IServiceScopeFactory scopeFactory,
    IOptions<PartsCatalogOptions> options,
    TimeProvider timeProvider,
    ILogger<PartsCatalogImportService> logger) : BackgroundService
{
    /// <summary>Attesa massima di un singolo <see cref="Task.Delay(TimeSpan)"/> (il limite è circa 49 giorni).</summary>
    private static readonly TimeSpan MaxDelayChunk = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.ImportEnabled)
        {
            logger.LogInformation("Importazione del catalogo dei pezzi disattivata (PartsCatalog:ImportEnabled)");
            return;
        }

        var (schedule, timeZone) = settings.ParseSchedule();
        try
        {
            await Task.Delay(settings.StartupDelay, timeProvider, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                var succeeded = await RunOnceAsync(stoppingToken);
                var nextRun = NextRun(schedule, timeZone, timeProvider.GetUtcNow(), succeeded ? null : settings.RetryInterval);
                logger.LogInformation("Prossima importazione del catalogo dei pezzi: {NextRun:u}", nextRun);
                await DelayUntilAsync(nextRun, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Arresto dell'applicazione.
        }
    }

    /// <summary>Importa catalogo e (in parte) peso e misure.</summary>
    /// <returns><c>false</c> se l'importazione del catalogo va ritentata presto.</returns>
    internal async Task<bool> RunOnceAsync(CancellationToken stoppingToken)
    {
        PartsImportOutcome outcome;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            outcome = await scope.ServiceProvider.GetRequiredService<PartsCatalogImporter>().ImportAsync(force: false, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            // L'errore è già registrato dall'importer (log e stato nel database).
            logger.LogDebug(ex, "Nuovo tentativo di importazione tra {RetryInterval}", options.Value.RetryInterval);
            return false;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PartPhysicalDataImporter>().ImportAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Importazione di peso e misure dei pezzi non riuscita");
        }

        // Un'altra istanza sta importando: si ricontrolla presto, così l'esito è visibile anche qui.
        return outcome != PartsImportOutcome.Busy;
    }

    /// <summary>
    /// Prossima esecuzione: la successiva della pianificazione o, dopo un errore, il nuovo tentativo se arriva prima.
    /// </summary>
    internal static DateTimeOffset NextRun(CronExpression schedule, TimeZoneInfo timeZone, DateTimeOffset now, TimeSpan? retryAfter)
    {
        var scheduled = schedule.GetNextOccurrence(now, timeZone) ?? DateTimeOffset.MaxValue;
        return retryAfter is { } retry && now + retry < scheduled ? now + retry : scheduled;
    }

    private async Task DelayUntilAsync(DateTimeOffset due, CancellationToken stoppingToken)
    {
        while (due - timeProvider.GetUtcNow() is var remaining && remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining < MaxDelayChunk ? remaining : MaxDelayChunk, timeProvider, stoppingToken);
        }
    }
}
