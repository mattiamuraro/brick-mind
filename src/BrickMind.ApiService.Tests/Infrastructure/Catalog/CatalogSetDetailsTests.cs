using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class CatalogSetDetailsTests
{
    [Test]
    public void From_MapsFieldsAndSortsPartsWithSparesLast()
    {
        var now = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        var set = CatalogSet.Create("75192-1");
        set.Synchronize(
            "Millennium Falcon", 2017, 7541, "https://img/1.jpg", null,
            ["https://img/1.jpg", "https://img/2.jpg"],
            [
                CatalogSetPart.Create("spare", "Plate", "Black", null, 1, true, null),
                CatalogSetPart.Create("red-b", "Tile", "Red", "C91A09", 2, false, null),
                CatalogSetPart.Create("black", "Brick", "Black", "05131D", 3, false, "https://img/p.jpg"),
                CatalogSetPart.Create("red-a", "Brick", "Red", "C91A09", 4, false, null)
            ],
            now);

        var details = CatalogSetDetails.From(set);

        Assert.Multiple(() =>
        {
            Assert.That(details.SetNumber, Is.EqualTo("75192-1"));
            Assert.That(details.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(details.Year, Is.EqualTo(2017));
            Assert.That(details.NumParts, Is.EqualTo(7541));
            Assert.That(details.ImageUrl, Is.EqualTo("https://img/1.jpg"));
            Assert.That(details.IsAvailable, Is.Null);
            Assert.That(details.LastSyncedUtc, Is.EqualTo(now));
            Assert.That(details.Images, Is.EqualTo(new[] { "https://img/1.jpg", "https://img/2.jpg" }));
            // Prima i pezzi normali per colore e nome, poi i ricambi.
            Assert.That(details.Parts.Select(p => p.PartNumber), Is.EqualTo(new[] { "black", "red-a", "red-b", "spare" }));
            Assert.That(details.Parts[0], Is.EqualTo(
                new CatalogSetDetails.Part("black", "Brick", "Black", "05131D", 3, false, "https://img/p.jpg")));
        });
    }
}
