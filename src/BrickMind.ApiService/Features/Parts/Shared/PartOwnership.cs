using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>
/// Quanti pezzi possiede l'utente: quelli contenuti nei set della collezione (per il numero di copie, ricambi
/// compresi: sono pezzi fisicamente disponibili) più quelli sfusi registrati a mano.
/// <para>
/// I set salvano il colore per nome (dal catalogo Rebrickable, lo stesso dei colori importati): l'abbinamento
/// con i colori del catalogo dei pezzi avviene per nome, senza distinzione di maiuscole.
/// </para>
/// </summary>
public static class PartOwnership
{
    public sealed record SetQuantity(string PartNumber, string ColorName, long Quantity);

    public sealed record LooseQuantity(string PartNumber, int ColorId, long Quantity);

    /// <summary>Codici dei pezzi contenuti nei set dell'utente (per i filtri).</summary>
    public static IQueryable<string> PartNumbersInSets(AppDbContext dbContext, Guid userId) =>
        from us in dbContext.UserSets
        where us.UserId == userId
        join p in dbContext.Set<CatalogSetPart>() on us.SetNumber equals p.SetNumber
        select p.PartNumber;

    /// <summary>Codici dei pezzi sfusi dell'utente (per i filtri).</summary>
    public static IQueryable<string> LoosePartNumbers(AppDbContext dbContext, Guid userId) =>
        dbContext.UserParts.Where(p => p.UserId == userId).Select(p => p.PartNumber);

    /// <summary>Totale posseduto (set + sfusi, tutti i colori) per ciascuno dei pezzi indicati.</summary>
    public static async Task<IReadOnlyDictionary<string, long>> TotalsAsync(
        AppDbContext dbContext,
        Guid userId,
        IReadOnlyCollection<string> partNumbers,
        CancellationToken cancellationToken)
    {
        var fromSets = await (
                from us in dbContext.UserSets
                where us.UserId == userId
                join p in dbContext.Set<CatalogSetPart>() on us.SetNumber equals p.SetNumber
                where partNumbers.Contains(p.PartNumber)
                group new { p.Quantity, Copies = us.Quantity } by p.PartNumber into g
                select new { PartNumber = g.Key, Quantity = g.Sum(x => (long)x.Quantity * x.Copies) })
            .ToListAsync(cancellationToken);

        var loose = await dbContext.UserParts
            .Where(p => p.UserId == userId && partNumbers.Contains(p.PartNumber))
            .GroupBy(p => p.PartNumber)
            .Select(g => new { PartNumber = g.Key, Quantity = g.Sum(p => (long)p.Quantity) })
            .ToListAsync(cancellationToken);

        var totals = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in fromSets.Concat(loose))
        {
            totals[item.PartNumber] = totals.GetValueOrDefault(item.PartNumber) + item.Quantity;
        }

        return totals;
    }

    /// <summary>Quantità nei set dell'utente di un pezzo, per nome del colore.</summary>
    public static async Task<IReadOnlyList<SetQuantity>> InSetsByColorAsync(
        AppDbContext dbContext,
        Guid userId,
        string partNumber,
        CancellationToken cancellationToken) =>
        await (
                from us in dbContext.UserSets
                where us.UserId == userId
                join p in dbContext.Set<CatalogSetPart>() on us.SetNumber equals p.SetNumber
                where p.PartNumber == partNumber
                group new { p.Quantity, Copies = us.Quantity } by p.ColorName into g
                select new SetQuantity(partNumber, g.Key, g.Sum(x => (long)x.Quantity * x.Copies)))
            .ToListAsync(cancellationToken);

    /// <summary>Pezzi sfusi dell'utente di un pezzo, per colore.</summary>
    public static async Task<IReadOnlyList<LooseQuantity>> LooseByColorAsync(
        AppDbContext dbContext,
        Guid userId,
        string partNumber,
        CancellationToken cancellationToken) =>
        await dbContext.UserParts
            .Where(p => p.UserId == userId && p.PartNumber == partNumber)
            .Select(p => new LooseQuantity(p.PartNumber, p.ColorId, p.Quantity))
            .ToListAsync(cancellationToken);
}
