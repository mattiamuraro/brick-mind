using BrickMind.Data.Parts;
using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>
/// Importa in background peso e misure dei pezzi dalla sorgente esterna (catalogo BrickLink), un pezzo alla volta,
/// entro il limite giornaliero <see cref="PartsCatalogOptions.PhysicalDataDailyLimit"/>: prima i pezzi presenti nei
/// set o tra gli sfusi degli utenti, poi i più diffusi. Con molti pezzi il catalogo si completa in più giorni.
/// <para>
/// Il budget conta anche le letture fatte dalla scheda di dettaglio nelle ultime 24 ore, così il totale delle chiamate
/// resta entro il limite anche se l'API viene riavviata più volte. Un errore della sorgente interrompe il giro
/// (es. quota esaurita): si riprende alla prossima importazione.
/// </para>
/// </summary>
public sealed class PartPhysicalDataImporter(
    AppDbContext dbContext,
    PartPhysicalDataStore store,
    IOptions<PartsCatalogOptions> options,
    TimeProvider timeProvider,
    ILogger<PartPhysicalDataImporter> logger)
{
    /// <returns>Pezzi aggiornati in questo giro.</returns>
    public async Task<int> ImportAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.PhysicalDataDailyLimit <= 0 || !store.IsSourceAvailable)
        {
            return 0;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var usedToday = await dbContext.CatalogParts.CountAsync(
            p => p.PhysicalDataSyncedUtc != null && p.PhysicalDataSyncedUtc > now.AddDays(-1), cancellationToken);
        var budget = settings.PhysicalDataDailyLimit - usedToday;
        if (budget <= 0)
        {
            logger.LogInformation("Limite giornaliero di peso e misure già raggiunto ({Limit} pezzi)", settings.PhysicalDataDailyLimit);
            return 0;
        }

        var partNumbers = await NextPartsAsync(budget, now - settings.PhysicalDataCacheDuration, cancellationToken);
        var updated = 0;
        foreach (var partNumber in partNumbers)
        {
            var part = await dbContext.CatalogParts.SingleAsync(p => p.PartNumber == partNumber, cancellationToken);
            try
            {
                await store.RefreshAsync(part, cancellationToken);
                updated++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Importazione di peso e misure interrotta al pezzo {PartNumber}: si riprende al prossimo giro", partNumber);
                break;
            }
            finally
            {
                dbContext.ChangeTracker.Clear();
            }

            await Task.Delay(settings.PhysicalDataRequestDelay, timeProvider, cancellationToken);
        }

        logger.LogInformation(
            "Peso e misure importati per {Updated} pezzi ({Remaining} ancora da importare)",
            updated, await CountMissingAsync(cancellationToken));
        return updated;
    }

    /// <summary>Pezzi mai letti o scaduti, in ordine di priorità.</summary>
    internal async Task<IReadOnlyList<string>> NextPartsAsync(int count, DateTime staleBefore, CancellationToken cancellationToken)
    {
        var inSets = dbContext.Set<CatalogSetPart>().Select(p => p.PartNumber);
        var loose = dbContext.UserParts.Select(p => p.PartNumber);

        return await dbContext.CatalogParts
            .AsNoTracking()
            .Where(p => p.PhysicalDataSyncedUtc == null || p.PhysicalDataSyncedUtc < staleBefore)
            .OrderByDescending(p => inSets.Contains(p.PartNumber) || loose.Contains(p.PartNumber))
            .ThenBy(p => p.PhysicalDataSyncedUtc != null)
            .ThenByDescending(p => p.SetCount)
            .ThenBy(p => p.PartNumber)
            .Take(count)
            .Select(p => p.PartNumber)
            .ToListAsync(cancellationToken);
    }

    private Task<int> CountMissingAsync(CancellationToken cancellationToken) =>
        dbContext.CatalogParts.CountAsync(p => p.PhysicalDataSyncedUtc == null, cancellationToken);
}
