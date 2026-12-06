namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Combina Rebrickable (fonte primaria: dati e inventario) con Brickset (disponibilità e foto aggiuntive).
/// Un errore di Brickset non impedisce il recupero del set: la disponibilità resta "non nota".
/// </summary>
public sealed class ExternalSetCatalogSource(
    RebrickableClient rebrickable,
    BricksetClient brickset,
    TimeProvider timeProvider,
    ILogger<ExternalSetCatalogSource> logger) : ISetCatalogSource, ISetCatalogSearch
{
    public async Task<IReadOnlyList<CatalogSearchResult>> SearchAsync(
        string text,
        int limit,
        CancellationToken cancellationToken)
    {
        var sets = await rebrickable.SearchSetsAsync(text, limit, cancellationToken);
        return sets
            .Select(s => new CatalogSearchResult(s.SetNum, s.Name, s.Year, s.NumParts, s.SetImgUrl))
            .ToList();
    }

    public async Task<ExternalSetData?> FindAsync(string setNumber, CancellationToken cancellationToken)
    {
        var set = await rebrickable.GetSetAsync(setNumber, cancellationToken);
        if (set is null)
        {
            return null;
        }

        var partsTask = rebrickable.GetSetPartsAsync(setNumber, cancellationToken);
        var bricksetTask = GetBricksetInfoAsync(setNumber, cancellationToken);
        await Task.WhenAll(partsTask, bricksetTask);

        var (isAvailable, bricksetImages) = await bricksetTask;
        var parts = (await partsTask)
            .Select(p => new ExternalSetPart(
                p.Part.PartNum,
                p.Part.Name,
                p.Color.Name,
                p.Color.Rgb,
                p.Quantity,
                p.IsSpare,
                p.Part.PartImgUrl))
            .ToList();

        var coverUrl = set.SetImgUrl ?? bricksetImages.FirstOrDefault();
        var imageUrls = new[] { coverUrl }.Concat(bricksetImages).OfType<string>().ToList();

        return new ExternalSetData(
            set.SetNum,
            set.Name,
            set.Year,
            set.NumParts,
            coverUrl,
            isAvailable,
            imageUrls,
            parts);
    }

    private async Task<(bool? IsAvailable, IReadOnlyList<string> ImageUrls)> GetBricksetInfoAsync(
        string setNumber,
        CancellationToken cancellationToken)
    {
        if (!brickset.IsConfigured)
        {
            return (null, []);
        }

        try
        {
            var set = await brickset.GetSetAsync(setNumber, cancellationToken);
            if (set is null)
            {
                return (null, []);
            }

            var additional = await brickset.GetAdditionalImagesAsync(set.SetId, cancellationToken);
            var images = new[] { set.Image?.ImageUrl }
                .Concat(additional.Select(i => i.ImageUrl))
                .OfType<string>()
                .ToList();

            return (SetAvailability.Evaluate(set, timeProvider.GetUtcNow().UtcDateTime), images);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Brickset non disponibile per il set {SetNumber}: disponibilità non determinata", setNumber);
            return (null, []);
        }
    }
}
