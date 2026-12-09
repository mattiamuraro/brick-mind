using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Tests.Features.Playground;
using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground;

public class PartInventoryTests : PlaygroundTestContext
{
    private async Task<OwnedParts> GetAsync(Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await Inventory(context).GetAsync(userId ?? UserId, CancellationToken.None);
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
    public void OwnedParts_MergesDuplicateKeys()
    {
        var owned = new OwnedParts(
        [
            new InventoryPart("3001", "Brick 2 x 4", "Red", null, null, 2),
            new InventoryPart("3001", "Brick 2 x 4", "RED", null, null, 3)
        ]);

        Assert.That(owned.QuantityOf("3001", "Red"), Is.EqualTo(5));
    }
}
