using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Tests.Domain.Sets;

public class CatalogSetTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    private static CatalogSetPart Part(string number) =>
        CatalogSetPart.Create(number, "Brick", "Red", "C91A09", 1, false, null);

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public void Create_RequiresSetNumber(string? setNumber)
    {
        Assert.That(() => CatalogSet.Create(setNumber!), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Synchronize_SetsAllData()
    {
        var set = CatalogSet.Create("75192-1");

        set.Synchronize("  Millennium Falcon ", 2017, 7541, "https://img/1.jpg", false, ["https://img/1.jpg"], [Part("3001")], Now);

        Assert.Multiple(() =>
        {
            Assert.That(set.SetNumber, Is.EqualTo("75192-1"));
            Assert.That(set.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(set.Year, Is.EqualTo(2017));
            Assert.That(set.NumParts, Is.EqualTo(7541));
            Assert.That(set.ImageUrl, Is.EqualTo("https://img/1.jpg"));
            Assert.That(set.IsAvailable, Is.False);
            Assert.That(set.LastSyncedUtc, Is.EqualTo(Now));
            Assert.That(set.Parts.Select(p => p.PartNumber), Is.EqualTo(new[] { "3001" }));
        });
    }

    [Test]
    public void Synchronize_RemovesBlankAndDuplicateImagesKeepingOrder()
    {
        var set = CatalogSet.Create("75192-1");

        set.Synchronize("Falcon", null, 1, null, null,
            ["https://img/A.jpg", "", "https://img/b.jpg", "https://img/a.jpg", "  ", "https://img/c.jpg"], [], Now);

        Assert.Multiple(() =>
        {
            Assert.That(set.Images.Select(i => i.Url),
                Is.EqualTo(new[] { "https://img/A.jpg", "https://img/b.jpg", "https://img/c.jpg" }));
            Assert.That(set.Images.Select(i => i.SortOrder), Is.EqualTo(new[] { 0, 1, 2 }));
        });
    }

    [Test]
    public void Synchronize_NegativeParts_BecomesZero()
    {
        var set = CatalogSet.Create("75192-1");

        set.Synchronize("Falcon", null, -5, null, null, [], [], Now);

        Assert.That(set.NumParts, Is.Zero);
    }

    [Test]
    public void Synchronize_ReplacesPreviousImagesAndParts()
    {
        var set = CatalogSet.Create("75192-1");
        set.Synchronize("Falcon", null, 1, null, null, ["https://img/old.jpg"], [Part("old")], Now);

        set.Synchronize("Falcon", null, 1, null, true, ["https://img/new.jpg"], [Part("new1"), Part("new2")], Now.AddDays(1));

        Assert.Multiple(() =>
        {
            Assert.That(set.Images.Select(i => i.Url), Is.EqualTo(new[] { "https://img/new.jpg" }));
            Assert.That(set.Parts.Select(p => p.PartNumber), Is.EqualTo(new[] { "new1", "new2" }));
            Assert.That(set.IsAvailable, Is.True);
            Assert.That(set.LastSyncedUtc, Is.EqualTo(Now.AddDays(1)));
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Synchronize_RequiresName(string name)
    {
        var set = CatalogSet.Create("75192-1");

        Assert.That(() => set.Synchronize(name, null, 1, null, null, [], [], Now), Throws.InstanceOf<ArgumentException>());
    }
}
