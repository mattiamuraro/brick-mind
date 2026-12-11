using System.Globalization;
using BrickMind.ApiService.Features.Dashboard;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.Data.Parts;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>
/// Peso e ingombro di un pezzo. Le misure in millimetri derivano da quelle in stud (passo 8 mm) e in
/// mattoncini (9,6 mm): sono l'ingombro nominale, non la misura al decimo del pezzo stampato.
/// </summary>
/// <param name="IsEstimate"><c>true</c> se ricavati dal nome del pezzo invece che da un catalogo.</param>
public sealed record PartPhysicalData(
    decimal? WeightGrams,
    decimal? WidthStuds,
    decimal? LengthStuds,
    decimal? HeightBricks,
    decimal? WidthMm,
    decimal? LengthMm,
    decimal? HeightMm,
    string Source,
    bool IsEstimate)
{
    public const decimal StudPitchMm = 8.0m;
    public const decimal BrickHeightMm = 9.6m;

    public const string BrickLinkSource = "Catalogo BrickLink";
    public const string EstimateSource = "Stima dal nome del pezzo";

    public static PartPhysicalData? FromCatalog(CatalogPart part)
    {
        if (part.WeightGrams is null && part.LengthStuds is null && part.WidthStuds is null && part.HeightBricks is null)
        {
            return null;
        }

        // BrickLink indica i due lati senza un ordine fisso: si mostra prima il lato corto.
        var (width, length) = Order(part.WidthStuds, part.LengthStuds);
        return Create(part.WeightGrams, width, length, part.HeightBricks, BrickLinkSource, isEstimate: false);
    }

    public static PartPhysicalData? Estimate(string partName)
    {
        if (PartEstimates.SizeOf(partName) is not { } size)
        {
            return null;
        }

        return Create(
            Math.Round((decimal)PartEstimates.For(partName).WeightGrams, 2),
            (decimal)size.WidthStuds,
            (decimal)size.LengthStuds,
            Math.Round((decimal)size.HeightBricks, 3),
            EstimateSource,
            isEstimate: true);
    }

    private static PartPhysicalData Create(
        decimal? weight,
        decimal? width,
        decimal? length,
        decimal? height,
        string source,
        bool isEstimate) =>
        new(
            weight,
            width,
            length,
            height,
            width * StudPitchMm,
            length * StudPitchMm,
            height is { } h ? Math.Round(h * BrickHeightMm, 1) : null,
            source,
            isEstimate);

    private static (decimal?, decimal?) Order(decimal? a, decimal? b) =>
        a is { } x && b is { } y && x > y ? (y, x) : (a, b);

    /// <summary>Numero BrickLink, anche frazionario (<c>"1/3"</c>); <c>null</c> se assente, zero o non valido.</summary>
    internal static decimal? ParseBrickLinkNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var parts = value.Trim().Split('/');
        if (parts.Length == 2
            && decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var numerator)
            && decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var denominator)
            && denominator > 0)
        {
            return numerator > 0 ? Math.Round(numerator / denominator, 3) : null;
        }

        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : null;
    }
}

/// <summary>Dati fisici di un pezzo letti da un catalogo esterno.</summary>
public sealed record ExternalPartPhysicalData(
    string BrickLinkNumber,
    decimal? WeightGrams,
    decimal? LengthStuds,
    decimal? WidthStuds,
    decimal? HeightBricks);

public interface IPartPhysicalDataSource
{
    bool IsAvailable { get; }

    /// <summary>Dati del pezzo, oppure <c>null</c> se la sorgente non lo conosce.</summary>
    Task<ExternalPartPhysicalData?> FindAsync(string partNumber, CancellationToken cancellationToken);
}

/// <summary>Nessuna sorgente configurata: peso e misure sono stimati dal nome.</summary>
public sealed class NoPartPhysicalDataSource : IPartPhysicalDataSource
{
    public bool IsAvailable => false;

    public Task<ExternalPartPhysicalData?> FindAsync(string partNumber, CancellationToken cancellationToken) =>
        Task.FromResult<ExternalPartPhysicalData?>(null);
}

/// <summary>
/// Catalogo BrickLink (richiede le credenziali). Il codice BrickLink del pezzo può differire da quello Rebrickable:
/// se è configurata la chiave Rebrickable si usa la corrispondenza indicata da Rebrickable, altrimenti lo stesso codice.
/// </summary>
public sealed class BrickLinkPartPhysicalDataSource(
    BrickLinkClient brickLink,
    RebrickableClient rebrickable,
    IOptions<CatalogOptions> catalogOptions) : IPartPhysicalDataSource
{
    public bool IsAvailable => brickLink.IsConfigured;

    public async Task<ExternalPartPhysicalData?> FindAsync(string partNumber, CancellationToken cancellationToken)
    {
        var brickLinkNumber = await ResolveBrickLinkNumberAsync(partNumber, cancellationToken);
        var item = await brickLink.GetPartAsync(brickLinkNumber, cancellationToken);
        if (item is null)
        {
            return null;
        }

        return new ExternalPartPhysicalData(
            item.No is { Length: > 0 } no ? no : brickLinkNumber,
            PartPhysicalData.ParseBrickLinkNumber(item.Weight),
            PartPhysicalData.ParseBrickLinkNumber(item.DimX),
            PartPhysicalData.ParseBrickLinkNumber(item.DimY),
            PartPhysicalData.ParseBrickLinkNumber(item.DimZ));
    }

    private async Task<string> ResolveBrickLinkNumberAsync(string partNumber, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(catalogOptions.Value.RebrickableApiKey))
        {
            return partNumber;
        }

        var details = await rebrickable.GetPartAsync(partNumber, cancellationToken);
        return details?.ExternalIds?.GetValueOrDefault("BrickLink") is [var first, ..] && !string.IsNullOrWhiteSpace(first)
            ? first
            : partNumber;
    }
}

/// <summary>
/// Dati fisici del pezzo: dal catalogo esterno, salvati sul pezzo e riletti dopo
/// <see cref="PartsCatalogOptions.PhysicalDataCacheDuration"/>; in mancanza, stimati dal nome. Li importa in
/// background <see cref="PartPhysicalDataImporter"/>; la scheda di dettaglio li legge subito se mancano.
/// </summary>
public sealed class PartPhysicalDataStore(
    AppDbContext dbContext,
    IPartPhysicalDataSource source,
    IOptions<PartsCatalogOptions> options,
    TimeProvider timeProvider,
    ILogger<PartPhysicalDataStore> logger)
{
    public bool IsSourceAvailable => source.IsAvailable;

    /// <summary>
    /// Dati per la scheda di dettaglio: un errore della sorgente non blocca la scheda (si usano i dati salvati o la stima).
    /// </summary>
    /// <param name="part">Pezzo tracciato dal contesto: i dati letti vengono salvati.</param>
    public async Task<PartPhysicalData?> GetAsync(CatalogPart part, CancellationToken cancellationToken)
    {
        if (IsStale(part) && source.IsAvailable)
        {
            try
            {
                await RefreshAsync(part, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Peso e misure del pezzo {PartNumber} non disponibili dalla sorgente esterna", part.PartNumber);
            }
        }

        return PartPhysicalData.FromCatalog(part) ?? PartPhysicalData.Estimate(part.Name);
    }

    public bool IsStale(CatalogPart part) =>
        part.PhysicalDataSyncedUtc is not { } synced
        || timeProvider.GetUtcNow().UtcDateTime - synced > options.Value.PhysicalDataCacheDuration;

    /// <summary>
    /// Rilegge e salva i dati del pezzo (anche se la sorgente non lo conosce, per non richiederlo fino alla scadenza).
    /// Le eccezioni della sorgente sono propagate.
    /// </summary>
    /// <returns><c>true</c> se la sorgente conosce il pezzo.</returns>
    public async Task<bool> RefreshAsync(CatalogPart part, CancellationToken cancellationToken)
    {
        var data = await source.FindAsync(part.PartNumber, cancellationToken);
        part.UpdatePhysicalData(
            data?.BrickLinkNumber, data?.WeightGrams, data?.LengthStuds, data?.WidthStuds, data?.HeightBricks,
            timeProvider.GetUtcNow().UtcDateTime);
        await dbContext.SaveChangesAsync(cancellationToken);
        return data is not null;
    }
}
