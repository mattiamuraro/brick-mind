using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;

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
/// </summary>
public sealed class PartInventory(AppDbContext dbContext)
{
    public async Task<OwnedParts> GetAsync(Guid userId, CancellationToken cancellationToken)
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
}
