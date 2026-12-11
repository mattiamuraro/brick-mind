using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Tests.Features.Playground;
using BrickMind.Data.Parts;
using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground;

public class PartInventoryTests : PlaygroundTestContext
{
    private async Task<OwnedParts> GetAsync(Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await Inventory(context).GetAsync(userId ?? UserId, CancellationToken.None);
    }

    private MemoryCache _cache = null!;

    [SetUp]
    public void CreateCache() => _cache = new MemoryCache(new MemoryCacheOptions());

    [TearDown]
    public void DisposeCache() => _cache.Dispose();

    private async Task<OwnedParts> GetCachedAsync(Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new PartInventory(context, _cache).GetAsync(userId ?? UserId, CancellationToken.None);
    }

    private static readonly CatalogSetPart[] RedBricks = [CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 5, false, null)];

    [Test]
    public async Task Cached_UnchangedCollection_ReusesTheInventory()
    {
        await AddOwnedSetAsync("1-1", 1, RedBricks);

        var first = await GetCachedAsync();
        var second = await GetCachedAsync();

        Assert.That(second, Is.SameAs(first));
    }

    [Test]
    public async Task Cached_AddedSet_RecomputesTheInventory()
    {
        await AddOwnedSetAsync("1-1", 1, RedBricks);
        await GetCachedAsync();

        await AddOwnedSetAsync("2-1", 1, CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 2, false, null));

        Assert.That((await GetCachedAsync()).QuantityOf("3001", "Red"), Is.EqualTo(7));
    }

    [Test]
    public async Task Cached_RemovedOrUpdatedSet_RecomputesTheInventory()
    {
        await AddOwnedSetAsync("1-1", 1, RedBricks);
        await AddOwnedSetAsync("2-1", 1, CatalogSetPart.Create("3020", "Plate 2 x 4", "Black", "05131D", 1, false, null));
        await GetCachedAsync();

        await using (var context = Database.CreateContext())
        {
            var sets = await context.UserSets.ToListAsync();
            sets.Single(s => s.SetNumber == "1-1").Update(3, null, Start);
            context.UserSets.Remove(sets.Single(s => s.SetNumber == "2-1"));
            await context.SaveChangesAsync();
        }

        var owned = await GetCachedAsync();

        Assert.Multiple(() =>
        {
            Assert.That(owned.QuantityOf("3001", "Red"), Is.EqualTo(15));
            Assert.That(owned.QuantityOf("3020", "Black"), Is.Zero);
        });
    }

    [Test]
    public async Task Cached_SetResynchronizedFromTheCatalog_RecomputesTheInventory()
    {
        await AddOwnedSetAsync("1-1", 1, RedBricks);
        await GetCachedAsync();

        await using (var context = Database.CreateContext())
        {
            var set = await context.CatalogSets.Include(s => s.Parts).SingleAsync();
            set.Synchronize("Set 1-1", 2026, 9, null, true, [],
                [CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 9, false, null)], Start.AddHours(1));
            await context.SaveChangesAsync();
        }

        Assert.That((await GetCachedAsync()).QuantityOf("3001", "Red"), Is.EqualTo(9));
    }

    [Test]
    public async Task Cached_IsPerUser()
    {
        var other = await AddUserAsync("luigi");
        await AddOwnedSetAsync("1-1", 1, RedBricks);
        await GetCachedAsync();

        var theirs = await GetCachedAsync(other.Id);

        Assert.That(theirs.Items, Is.Empty);
    }

    [Test]
    public async Task EmptyCollection_HasNoParts()
    {
        var owned = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(owned.Items, Is.Empty);
            Assert.That(owned.QuantityOf("3001", "Red"), Is.Zero);
        });
    }

    [Test]
    public async Task SumsPartsAcrossSetsAndCopies_IncludingSpares()
    {
        var other = await AddUserAsync("luigi");
        await AddOwnedSetAsync("1-1", 2,
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 5, false, "https://img/3001.jpg"),
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 1, true, null),
            CatalogSetPart.Create("3020", "Plate 2 x 4", "Black", "05131D", 1, false, null));
        await AddOwnedSetAsync("2-1", 1,
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 3, false, null),
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Blue", "0055BF", 7, false, null));
        await AddOwnedSetAsync(other.Id, "2-1", 10);

        var owned = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(owned.Items.Select(p => (p.PartNumber, p.ColorName, p.Quantity)), Is.EqualTo(new[]
            {
                ("3001", "Red", 15L),
                ("3001", "Blue", 7L),
                ("3020", "Black", 2L)
            }));
            Assert.That(owned.Find("3001", "red")!.ImageUrl, Is.EqualTo("https://img/3001.jpg"));
            Assert.That(owned.QuantityOf(" 3001 ", "RED"), Is.EqualTo(15));
            Assert.That(owned.Find("3001", "Green"), Is.Null);
        });
    }

    [Test]
    public void Fingerprint_DependsOnlyOnTheContent()
    {
        InventoryPart Part(string number, string color, long quantity) => new(number, "Brick", color, null, null, quantity);

        var a = new OwnedParts([Part("3001", "Red", 5), Part("3020", "Black", 1)]);
        var sameReordered = new OwnedParts([Part("3020", "black", 1), Part("3001", "RED", 5)]);
        var moreBricks = new OwnedParts([Part("3001", "Red", 6), Part("3020", "Black", 1)]);

        Assert.Multiple(() =>
        {
            Assert.That(sameReordered.Fingerprint, Is.EqualTo(a.Fingerprint));
            Assert.That(moreBricks.Fingerprint, Is.Not.EqualTo(a.Fingerprint));
            Assert.That(OwnedParts.Empty.Fingerprint, Is.Not.EqualTo(a.Fingerprint));
        });
    }

    [Test]
    public void OwnedParts_MergesDuplicateKeys()
    {
        var owned = new OwnedParts(
        [
            new InventoryPart("3001", "Brick 2 x 4", "Red", null, null, 2),
            new InventoryPart("3001", "Brick 2 x 4", "RED", null, null, 3)
        ]);

        Assert.That(owned.QuantityOf("3001", "Red"), Is.EqualTo(5));
    }
    /// <summary>Importa il catalogo dei pezzi di esempio e registra pezzi sfusi per l'utente.</summary>
    private async Task AddLooseAsync(params (string PartNumber, int ColorId, int Quantity)[] parts)
    {
        await using var context = Database.CreateContext();
        if (!await context.CatalogParts.AnyAsync())
        {
            await new PartsCatalogImporter(
                    context,
                    new SamplePartsCatalogSource(Clock),
                    Microsoft.Extensions.Options.Options.Create(new PartsCatalogOptions()),
                    Clock,
                    NullLogger<PartsCatalogImporter>.Instance)
                .ImportAsync(force: false, CancellationToken.None);
        }

        foreach (var (partNumber, colorId, quantity) in parts)
        {
            var existing = await context.UserParts.SingleOrDefaultAsync(
                p => p.UserId == UserId && p.PartNumber == partNumber && p.ColorId == colorId);
            if (existing is null)
            {
                context.UserParts.Add(UserPart.Create(UserId, partNumber, colorId, quantity, Start));
            }
            else
            {
                existing.SetQuantity(quantity, Start.AddMinutes(1));
            }
        }

        await context.SaveChangesAsync();
    }

    [Test]
    public async Task LooseParts_AreAddedToThePartsOfTheSets()
    {
        await AddOwnedSetAsync("1-1", 2, RedBricks);
        await AddLooseAsync(("3001", 4, 3), ("3062a", 7, 2));

        var owned = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(owned.QuantityOf("3001", "Red"), Is.EqualTo(13));
            Assert.That(owned.Items.Count(p => p.PartNumber == "3001"), Is.EqualTo(1), "una sola riga per pezzo e colore");
            Assert.That(owned.Find("3062a", "Light Gray"), Is.EqualTo(
                new InventoryPart("3062a", "Brick Round 1 x 1 Solid Stud", "Light Gray", "9BA19D", null, 2)));
        });
    }

    [Test]
    public async Task Cached_ChangedLooseParts_RecomputesTheInventory()
    {
        await AddLooseAsync(("3001", 4, 3));
        await GetCachedAsync();

        await AddLooseAsync(("3001", 4, 8));

        Assert.That((await GetCachedAsync()).QuantityOf("3001", "Red"), Is.EqualTo(8));
    }
}
