using BrickMind.ApiService.Domain.Playground;

namespace BrickMind.ApiService.Tests.Domain.Playground;

public class DesignModelsTests
{
    private static readonly BuildPlan Plan = new(
        "Faro",
        "Descrizione",
        "8 x 8",
        "Facile",
        [
            new BuildStep(1, "Base", "…", [new BuildPart("3001", "Brick 2 x 4", "Red", 2), new BuildPart("3003", "Brick 2 x 2", "White", 5)]),
            new BuildStep(2, "Torre", "…", [new BuildPart("3001", "Brick 2 x 4", "red", 4)])
        ]);

    [Test]
    public void Parts_AreSummedAcrossStepsByPartAndColor()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Plan.Parts.Select(p => (p.PartNumber, p.Quantity)), Is.EqualTo(new[] { ("3001", 6), ("3003", 5) }));
            Assert.That(Plan.Parts[0].ColorName, Is.EqualTo("Red"), "si tiene la prima grafia del colore");
            Assert.That(Plan.PartCount, Is.EqualTo(11));
        });
    }

    [Test]
    public void Json_RoundTripsPlanWithoutDerivedProperties()
    {
        var json = DesignJson.Serialize(Plan);
        var restored = DesignJson.Deserialize<BuildPlan>(json)!;

        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Not.Contain("\"quantity\":6"), "la distinta aggregata non viene salvata");
            Assert.That(json, Does.Not.Contain("partCount"));
            Assert.That(restored.Steps, Has.Count.EqualTo(2));
            Assert.That(restored.Steps[0].Parts, Is.EqualTo(Plan.Steps[0].Parts));
            Assert.That(restored.PartCount, Is.EqualTo(11));
        });
    }

    [Test]
    public void Json_RoundTripsDraft()
    {
        var draft = new DesignDraft("Faro", "Riassunto", ["Luce"], null, 120, ["Red"]);

        var restored = DesignJson.Deserialize<DesignDraft>(DesignJson.Serialize(draft))!;

        Assert.Multiple(() =>
        {
            Assert.That(restored.Title, Is.EqualTo("Faro"));
            Assert.That(restored.Features, Is.EqualTo(new[] { "Luce" }));
            Assert.That(restored.EstimatedPartCount, Is.EqualTo(120));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public void Json_Deserialize_EmptyIsNull(string? json)
    {
        Assert.That(DesignJson.Deserialize<DesignDraft>(json), Is.Null);
    }

    [TestCase("Red", "C91A09")]
    [TestCase(" light bluish gray ", "A0A5A9")]
    [TestCase("Colore inventato", null)]
    [TestCase(null, null)]
    public void BrickColors_MapsKnownNames(string? name, string? expected)
    {
        Assert.That(BrickColors.ToRgb(name), Is.EqualTo(expected));
    }
}
