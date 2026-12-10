using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Cache su database del catalogo: legge il set dal DB e, se assente o scaduto, lo (ri)scarica
/// dalla sorgente esterna. Se la sorgente non risponde si usa la copia in cache, se presente.
/// <para>
/// Un set può avere migliaia di pezzi: prima si controlla con una lettura leggera se la copia è ancora
/// valida; in quel caso il set completo si legge senza tracciamento (nessuno lo modifica), e chi
/// serve solo il riepilogo (<see cref="GetSummaryOrSynchronizeAsync"/>) non legge affatto pezzi e immagini.
/// Il grafo tracciato si carica solo quando va sincronizzato.
/// </para>
/// </summary>
public sealed class CatalogSetStore(
    AppDbContext dbContext,
    ISetCatalogSource source,
    IOptions<CatalogOptions> options,
    TimeProvider timeProvider,
    ILogger<CatalogSetStore> logger)
{
    public async Task<Result<CatalogSet>> GetOrSynchronizeAsync(
        string setNumber,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        if (!forceRefresh && await IsFreshAsync(setNumber, cancellationToken))
        {
            var fresh = await LoadAsync(setNumber, tracked: false, cancellationToken);
            if (fresh is not null)
            {
                return fresh;
            }
        }

        return await SynchronizeAsync(setNumber, forceRefresh, cancellationToken);
    }

    /// <summary>
    /// Come <see cref="GetOrSynchronizeAsync"/>, ma restituisce solo i dati principali del set: se la copia
    /// in cache è valida non legge pezzi e immagini.
    /// </summary>
    public async Task<Result<CatalogSetSummary>> GetSummaryOrSynchronizeAsync(
        string setNumber,
        CancellationToken cancellationToken)
    {
        var minSyncedUtc = timeProvider.GetUtcNow().UtcDateTime - options.Value.CacheDuration;
        var summary = await dbContext.CatalogSets
            .AsNoTracking()
            .Where(s => s.SetNumber == setNumber && s.LastSyncedUtc > minSyncedUtc)
            .Select(s => new CatalogSetSummary(s.SetNumber, s.Name, s.Year, s.NumParts, s.ImageUrl, s.IsAvailable))
            .SingleOrDefaultAsync(cancellationToken);
        if (summary is not null)
        {
            return summary;
        }

        var set = await SynchronizeAsync(setNumber, forceRefresh: false, cancellationToken);
        return set.IsSuccess ? CatalogSetSummary.From(set.Value) : set.Error;
    }

    private Task<bool> IsFreshAsync(string setNumber, CancellationToken cancellationToken)
    {
        var minSyncedUtc = timeProvider.GetUtcNow().UtcDateTime - options.Value.CacheDuration;
        return dbContext.CatalogSets.AnyAsync(s => s.SetNumber == setNumber && s.LastSyncedUtc > minSyncedUtc, cancellationToken);
    }

    private async Task<Result<CatalogSet>> SynchronizeAsync(
        string setNumber,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var cached = await LoadAsync(setNumber, tracked: true, cancellationToken);

        // Diventato valido nel frattempo (un'altra richiesta l'ha appena sincronizzato).
        if (cached is not null && !forceRefresh && now - cached.LastSyncedUtc < options.Value.CacheDuration)
        {
            return cached;
        }

        ExternalSetData? data;
        try
        {
            data = await source.FindAsync(setNumber, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Impossibile leggere il set {SetNumber} dal catalogo esterno", setNumber);
            return cached is not null ? cached : SetErrors.CatalogUnavailable;
        }

        if (data is null)
        {
            return cached is not null ? cached : SetErrors.NotFoundInCatalog(setNumber);
        }

        var set = cached ?? CatalogSet.Create(setNumber);
        set.Synchronize(
            data.Name,
            data.Year,
            data.NumParts,
            data.ImageUrl,
            data.IsAvailable,
            data.ImageUrls,
            data.Parts.Select(p => CatalogSetPart.Create(
                p.PartNumber, p.Name, p.ColorName, p.ColorRgb, p.Quantity, p.IsSpare, p.ImageUrl)),
            now);

        if (cached is null)
        {
            dbContext.CatalogSets.Add(set);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return set;
        }
        catch (DbUpdateException ex) when (cached is null)
        {
            // Un'altra richiesta ha inserito lo stesso set in parallelo: si usa quella copia.
            logger.LogInformation(ex, "Set {SetNumber} inserito in parallelo, rilettura dal database", setNumber);
            dbContext.ChangeTracker.Clear();
            var existing = await LoadAsync(setNumber, tracked: false, cancellationToken);
            return existing is not null ? existing : SetErrors.CatalogUnavailable;
        }
    }

    private Task<CatalogSet?> LoadAsync(string setNumber, bool tracked, CancellationToken cancellationToken)
    {
        var query = dbContext.CatalogSets
            .Include(s => s.Images)
            .Include(s => s.Parts)
            .AsSplitQuery();
        return (tracked ? query : query.AsNoTracking())
            .SingleOrDefaultAsync(s => s.SetNumber == setNumber, cancellationToken);
    }
}
