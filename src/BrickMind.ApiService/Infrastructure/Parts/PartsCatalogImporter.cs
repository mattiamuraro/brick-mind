using System.Diagnostics;
using BrickMind.Data.Parts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Parts;

public enum PartsImportOutcome
{
    /// <summary>Catalogo importato (prima volta o dati cambiati).</summary>
    Imported,

    /// <summary>La sorgente non è cambiata dall'ultima importazione.</summary>
    Unchanged,

    /// <summary>Un'altra istanza sta già importando.</summary>
    Busy
}

/// <summary>
/// Importa il catalogo dei pezzi dalla sorgente nel database: aggiunge i pezzi nuovi e aggiorna quelli esistenti,
/// senza mai cancellarne (gli utenti possono averli tra i pezzi sfusi). Lavora a blocchi di
/// <see cref="PartsCatalogOptions.ImportBatchSize"/> pezzi per contenere memoria e durata delle transazioni:
/// i pezzi invariati non generano scritture.
/// </summary>
public sealed class PartsCatalogImporter(
    AppDbContext dbContext,
    IPartsCatalogSource source,
    IOptions<PartsCatalogOptions> options,
    TimeProvider timeProvider,
    ILogger<PartsCatalogImporter> logger)
{
    public async Task<PartsImportOutcome> ImportAsync(bool force, CancellationToken cancellationToken)
    {
        if (!await TryAcquireLeaseAsync(cancellationToken))
        {
            logger.LogInformation("Importazione del catalogo dei pezzi già in corso su un'altra istanza");
            return PartsImportOutcome.Busy;
        }

        try
        {
            var signature = await source.GetSignatureAsync(cancellationToken);
            var state = await dbContext.PartsImportStates.SingleAsync(s => s.Id == PartsImportState.SingletonId, cancellationToken);

            if (!force && signature is not null && state.LastImportedUtc is not null && signature == state.SourceSignature)
            {
                state.MarkUnchanged(Now());
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Catalogo dei pezzi già aggiornato ({Source})", source.Name);
                return PartsImportOutcome.Unchanged;
            }

            var stopwatch = Stopwatch.StartNew();
            var snapshot = await source.LoadAsync(cancellationToken);
            logger.LogInformation(
                "Catalogo {Source} letto in {Elapsed}: {Parts} pezzi, {Colors} colori",
                source.Name, stopwatch.Elapsed, snapshot.Parts.Count, snapshot.Colors.Count);

            await UpsertCategoriesAsync(snapshot.Categories, cancellationToken);
            await UpsertColorsAsync(snapshot.Colors, cancellationToken);
            var (added, changedRows) = await UpsertPartsAsync(snapshot.Parts, cancellationToken);

            state = await dbContext.PartsImportStates.SingleAsync(s => s.Id == PartsImportState.SingletonId, cancellationToken);
            state.MarkImported(Now(), signature, snapshot.Parts.Count, snapshot.Colors.Count);
            await dbContext.SaveChangesAsync(cancellationToken);

            logger.LogInformation(
                "Catalogo dei pezzi importato in {Elapsed}: {Added} pezzi nuovi, {ChangedRows} righe scritte",
                stopwatch.Elapsed, added, changedRows);
            return PartsImportOutcome.Imported;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            await RecordFailureAsync(ex);
            throw;
        }
        finally
        {
            await ReleaseLeaseAsync();
        }
    }

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    private async Task<bool> TryAcquireLeaseAsync(CancellationToken cancellationToken)
    {
        var now = Now();
        var until = now + options.Value.ImportLease;
        var acquired = await dbContext.PartsImportStates
            .Where(s => s.Id == PartsImportState.SingletonId && (s.LeaseUntilUtc == null || s.LeaseUntilUtc < now))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseUntilUtc, until), cancellationToken);
        return acquired == 1;
    }

    private async Task ReleaseLeaseAsync()
    {
        try
        {
            dbContext.ChangeTracker.Clear();
            await dbContext.PartsImportStates
                .Where(s => s.Id == PartsImportState.SingletonId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseUntilUtc, (DateTime?)null), CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Il lease scade comunque da solo.
            logger.LogWarning(ex, "Impossibile rilasciare il lock dell'importazione del catalogo dei pezzi");
        }
    }

    private async Task RecordFailureAsync(Exception exception)
    {
        logger.LogError(exception, "Importazione del catalogo dei pezzi da {Source} non riuscita", source.Name);
        try
        {
            dbContext.ChangeTracker.Clear();
            var state = await dbContext.PartsImportStates.SingleAsync(s => s.Id == PartsImportState.SingletonId, CancellationToken.None);
            state.MarkFailed(Now(), exception.Message);
            await dbContext.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Impossibile salvare l'esito dell'importazione del catalogo dei pezzi");
        }
    }

    private async Task UpsertCategoriesAsync(IReadOnlyList<ImportedCategory> categories, CancellationToken cancellationToken)
    {
        var existing = await dbContext.CatalogPartCategories.ToDictionaryAsync(c => c.Id, cancellationToken);
        foreach (var imported in categories.DistinctBy(c => c.Id))
        {
            if (!existing.TryGetValue(imported.Id, out var category))
            {
                category = CatalogPartCategory.Create(imported.Id);
                dbContext.CatalogPartCategories.Add(category);
            }

            category.Update(imported.Name);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    private async Task UpsertColorsAsync(IReadOnlyList<ImportedColor> colors, CancellationToken cancellationToken)
    {
        var existing = await dbContext.CatalogColors.ToDictionaryAsync(c => c.Id, cancellationToken);
        foreach (var imported in colors.DistinctBy(c => c.Id))
        {
            if (!existing.TryGetValue(imported.Id, out var color))
            {
                color = CatalogColor.Create(imported.Id);
                dbContext.CatalogColors.Add(color);
            }

            color.Update(imported.Name, imported.Rgb, imported.IsTransparent, imported.BrickLinkId);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <returns>Pezzi nuovi e righe (pezzi e colori) effettivamente scritte.</returns>
    private async Task<(int Added, int ChangedRows)> UpsertPartsAsync(
        IReadOnlyList<ImportedPart> parts,
        CancellationToken cancellationToken)
    {
        var batchSize = Math.Max(1, options.Value.ImportBatchSize);
        var added = 0;
        var changedRows = 0;

        foreach (var batch in parts.Chunk(batchSize))
        {
            var numbers = batch.Select(p => p.PartNumber).ToList();
            var existing = await dbContext.CatalogParts
                .Include(p => p.Colors)
                .Where(p => numbers.Contains(p.PartNumber))
                .ToDictionaryAsync(p => p.PartNumber, StringComparer.OrdinalIgnoreCase, cancellationToken);

            foreach (var imported in batch)
            {
                if (!existing.TryGetValue(imported.PartNumber, out var part))
                {
                    part = CatalogPart.Create(imported.PartNumber);
                    dbContext.CatalogParts.Add(part);
                    added++;
                }

                part.UpdateFromCatalog(
                    imported.Name,
                    imported.CategoryId,
                    imported.Material,
                    imported.YearFrom,
                    imported.YearTo,
                    imported.SetCount,
                    imported.ImageUrl,
                    imported.Colors);
            }

            // I valori assegnati uguali a quelli salvati non marcano l'entità come modificata.
            changedRows += await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
        }

        return (added, changedRows);
    }
}
