using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Cache su database del catalogo: legge il set dal DB e, se assente o scaduto, lo (ri)scarica
/// dalla sorgente esterna. Se la sorgente non risponde si usa la copia in cache, se presente.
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
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var cached = await LoadAsync(setNumber, cancellationToken);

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
            var existing = await LoadAsync(setNumber, cancellationToken);
            return existing is not null ? existing : SetErrors.CatalogUnavailable;
        }
    }

    private Task<CatalogSet?> LoadAsync(string setNumber, CancellationToken cancellationToken) =>
        dbContext.CatalogSets
            .Include(s => s.Images)
            .Include(s => s.Parts)
            .AsSplitQuery()
            .SingleOrDefaultAsync(s => s.SetNumber == setNumber, cancellationToken);
}
