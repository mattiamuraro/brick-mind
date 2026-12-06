using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Tests.Domain.Sets;

public class CatalogSetPartTests
{
    [Test]
    public void Create_SetsAllFields()
    {
        var part = CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "c91a09", 12, true, "https://img/3001.jpg");

        Assert.Multiple(() =>
        {
            Assert.That(part.PartNumber, Is.EqualTo("3001"));
            Assert.That(part.Name, Is.EqualTo("Brick 2 x 4"));
            Assert.That(part.ColorName, Is.EqualTo("Red"));
            Assert.That(part.ColorRgb, Is.EqualTo("C91A09"));
            Assert.That(part.Quantity, Is.EqualTo(12));
            Assert.That(part.IsSpare, Is.True);
            Assert.That(part.ImageUrl, Is.EqualTo("https://img/3001.jpg"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("FFF")]
    [TestCase("#C91A09")]
    public void Create_InvalidRgb_IsDiscarded(string? rgb)
    {
        Assert.That(CatalogSetPart.Create("3001", "Brick", "Red", rgb, 1, false, null).ColorRgb, Is.Null);
    }

    [Test]
    public void Create_TruncatesLongNames()
    {
        var part = CatalogSetPart.Create(
            "3001",
            new string('n', CatalogSetPart.PartNameMaxLength + 10),
            new string('c', CatalogSetPart.ColorNameMaxLength + 10),
            null, 1, false, null);

        Assert.Multiple(() =>
        {
            Assert.That(part.Name, Has.Length.EqualTo(CatalogSetPart.PartNameMaxLength));
            Assert.That(part.ColorName, Has.Length.EqualTo(CatalogSetPart.ColorNameMaxLength));
        });
    }

    [Test]
    public void Create_TooLongImageUrl_IsDiscarded()
    {
        var url = "https://img/" + new string('x', CatalogSet.UrlMaxLength);

        Assert.That(CatalogSetPart.Create("3001", "Brick", "Red", null, 1, false, url).ImageUrl, Is.Null);
    }

    [Test]
    public void Create_NegativeQuantity_BecomesZero()
    {
        Assert.That(CatalogSetPart.Create("3001", "Brick", "Red", null, -3, false, null).Quantity, Is.Zero);
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Create_RequiresPartNumber(string partNumber)
    {
        Assert.That(() => CatalogSetPart.Create(partNumber, "Brick", "Red", null, 1, false, null),
            Throws.InstanceOf<ArgumentException>());
    }
}
