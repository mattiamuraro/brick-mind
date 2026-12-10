using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BrickMind.ApiService.Infrastructure.Playground;

/// <summary>Pezzo (forma + colore) posseduto dall'utente, sommato su tutti i set e le copie.</summary>
public sealed record InventoryPart(
    string PartNumber,
    string Name,
    string ColorName,
    string? ColorRgb,
    string? ImageUrl,
    long Quantity);

/// <summary>Pezzi posseduti, con ricerca per codice + colore (senza distinzione di maiuscole).</summary>
public sealed class OwnedParts
{
    private readonly Dictionary<(string, string), InventoryPart> _byKey;

    public OwnedParts(IEnumerable<InventoryPart> parts)
    {
        Items = parts
            .OrderByDescending(p => p.Quantity)
            .ThenBy(p => p.PartNumber, StringComparer.Ordinal)
            .ThenBy(p => p.ColorName, StringComparer.Ordinal)
            .ToList();
        _byKey = Items
            .GroupBy(p => Key(p.PartNumber, p.ColorName))
            .ToDictionary(g => g.Key, g => g.First() with { Quantity = g.Sum(p => p.Quantity) });
    }

    public static readonly OwnedParts Empty = new([]);

    private string? _fingerprint;

    /// <summary>
    /// Impronta del contenuto (pezzi, colori e quantità): uguale per inventari uguali. Serve come chiave
    /// di cache per ciò che dipende dai pezzi disponibili (es. l'anteprima con i soli pezzi propri).
    /// </summary>
    public string Fingerprint => _fingerprint ??= ComputeFingerprint();

    private string ComputeFingerprint()
    {
        var content = new System.Text.StringBuilder();
        foreach (var (key, part) in _byKey.OrderBy(e => e.Key.Item1, StringComparer.Ordinal).ThenBy(e => e.Key.Item2, StringComparer.Ordinal))
        {
            content.Append(key.Item1).Append('|').Append(key.Item2).Append('|').Append(part.Quantity).Append(';');
        }

        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content.ToString())), 0, 12);
    }

    /// <summary>Inventario dalla riga più abbondante.</summary>
    public IReadOnlyList<InventoryPart> Items { get; }

    public InventoryPart? Find(string partNumber, string colorName) =>
        _byKey.GetValueOrDefault(Key(partNumber, colorName));

    public long QuantityOf(string partNumber, string colorName) => Find(partNumber, colorName)?.Quantity ?? 0;

    private static (string, string) Key(string partNumber, string colorName) =>
        (partNumber.Trim().ToUpperInvariant(), colorName.Trim().ToUpperInvariant());
}

/// <summary>
/// Inventario dei pezzi dell'utente ricavato dai set della collezione. A differenza delle statistiche
/// della dashboard include i ricambi: sono pezzi fisicamente disponibili per una nuova costruzione.
/// <para>
/// L'aggregazione (tutti i pezzi di tutti i set, raggruppati per codice e colore) è costosa e serve a ogni
/// lettura di un progetto completo, a ogni anteprima e a ogni lavoro del portale: il risultato è tenuto in
/// cache per utente insieme a un'impronta della collezione (set, copie, ultima modifica, ultima
/// sincronizzazione dei set col catalogo), letta con una query leggera. Se l'impronta cambia (set aggiunto,
/// modificato o rimosso, pezzi del set aggiornati dal catalogo) l'inventario viene ricalcolato: niente da
/// invalidare a mano e nessun dato vecchio, anche con più istanze dell'API.
/// </para>
/// </summary>
public sealed class PartInventory(AppDbContext dbContext, IMemoryCache? cache = null)
{
    internal static readonly TimeSpan CacheSlidingExpiration = TimeSpan.FromMinutes(10);

    internal static readonly TimeSpan CacheAbsoluteExpiration = TimeSpan.FromHours(1);

    public async Task<OwnedParts> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (cache is null)
        {
            return await LoadAsync(userId, cancellationToken);
        }

        var stamp = await StampAsync(userId, cancellationToken);
        var key = CacheKey(userId);
        if (cache.TryGetValue(key, out CachedInventory? cached) && cached!.Stamp == stamp)
        {
            return cached.Parts;
        }

        var parts = await LoadAsync(userId, cancellationToken);
        cache.Set(key, new CachedInventory(stamp, parts), new MemoryCacheEntryOptions
        {
            SlidingExpiration = CacheSlidingExpiration,
            AbsoluteExpirationRelativeToNow = CacheAbsoluteExpiration
        });
        return parts;
    }

    internal static string CacheKey(Guid userId) => $"playground:inventory:{userId:N}";

    /// <summary>Impronta della collezione: cambia a ogni modifica che può cambiare l'inventario.</summary>
    private async Task<CollectionStamp> StampAsync(Guid userId, CancellationToken cancellationToken)
    {
        var stamp = await dbContext.UserSets
            .AsNoTracking()
            .Where(us => us.UserId == userId)
            .GroupBy(_ => 1)
            .Select(g => new CollectionStamp(
                g.Count(),
                g.Sum(us => (long)us.Quantity),
                g.Max(us => us.UpdatedAtUtc),
                g.Max(us => us.Set!.LastSyncedUtc)))
            .SingleOrDefaultAsync(cancellationToken);
        return stamp ?? CollectionStamp.Empty;
    }

    private async Task<OwnedParts> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var parts = await (
                from us in dbContext.UserSets
                where us.UserId == userId
                join p in dbContext.Set<CatalogSetPart>() on us.SetNumber equals p.SetNumber
                group new { p, us.Quantity } by new { p.PartNumber, p.ColorName } into g
                select new InventoryPart(
                    g.Key.PartNumber,
                    g.Max(x => x.p.Name)!,
                    g.Key.ColorName,
                    g.Max(x => x.p.ColorRgb),
                    g.Max(x => x.p.ImageUrl),
                    g.Sum(x => (long)x.p.Quantity * x.Quantity)))
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return new OwnedParts(parts.Where(p => p.Quantity > 0));
    }

    private sealed record CollectionStamp(int Sets, long Copies, DateTime LastChangeUtc, DateTime LastSyncUtc)
    {
        public static readonly CollectionStamp Empty = new(0, 0, DateTime.MinValue, DateTime.MinValue);
    }

    private sealed record CachedInventory(CollectionStamp Stamp, OwnedParts Parts);
}
