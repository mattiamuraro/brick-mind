using BrickMind.ApiService.Domain.Playground;

namespace BrickMind.ApiService.Tests.Domain.Playground;

public class DesignBriefTests
{
    private static readonly DesignBrief Complete = new("Faro", "alto 30 cm", ["Red", "White"]);

    [Test]
    public void MissingEssentials_ListsSubjectSizeAndColorsStillUndecided()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new DesignBrief().MissingEssentials, Is.EqualTo(new[] { "subject", "size", "colors" }));
            Assert.That(new DesignBrief("Faro", " ", []).MissingEssentials, Is.EqualTo(new[] { "size", "colors" }));
            Assert.That(Complete.MissingEssentials, Is.Empty);
            Assert.That(Complete.HasEssentials, Is.True);
        });
    }

    [Test]
    public void Merge_UpdatesDecidedFieldsAndKeepsTheOnesTheModelLeftOut()
    {
        var current = Complete with { Purpose = "esposizione", Details = ["lanterna nera"] };

        var merged = current.Merge(new DesignBrief(Size: " alto 20 cm ", Colors: [], Style: "cartoon"));

        Assert.Multiple(() =>
        {
            Assert.That(merged.Subject, Is.EqualTo("Faro"));
            Assert.That(merged.Size, Is.EqualTo("alto 20 cm"));
            Assert.That(merged.Colors, Is.EqualTo(new[] { "Red", "White" }), "lista vuota: restano i colori decisi");
            Assert.That(merged.Purpose, Is.EqualTo("esposizione"));
            Assert.That(merged.Style, Is.EqualTo("cartoon"));
            Assert.That(merged.Details, Is.EqualTo(new[] { "lanterna nera" }));
            Assert.That(current.Merge(null), Is.SameAs(current));
        });
    }

    [Test]
    public void Merge_NewListsReplaceThePreviousOnes()
    {
        var merged = Complete.Merge(new DesignBrief(Colors: ["Blue"]));

        Assert.That(merged.Colors, Is.EqualTo(new[] { "Blue" }), "l'utente può cambiare idea sui colori");
    }

    [Test]
    public void IsEmpty_OnlyWithoutAnyDecision()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new DesignBrief(Colors: [], Details: []).IsEmpty, Is.True);
            Assert.That(new DesignBrief(Style: "micro").IsEmpty, Is.False);
        });
    }

    [TestCase(1, IdeationStage.Clarifying)]
    [TestCase(3, IdeationStage.Clarifying)]
    [TestCase(4, IdeationStage.WrapUp)]
    [TestCase(9, IdeationStage.WrapUp)]
    public void Stage_WithoutEssentials_DependsOnTheUserMessages(int userMessages, IdeationStage expected)
    {
        Assert.That(Ideation.Stage(new DesignBrief("Faro"), userMessages, wrapUpAfterUserMessages: 4), Is.EqualTo(expected));
    }

    [Test]
    public void Stage_WithEssentials_IsReadyFromTheFirstMessage()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Ideation.Stage(Complete, 1, 4), Is.EqualTo(IdeationStage.EssentialsKnown));
            Assert.That(Ideation.Stage(Complete, 10, 4), Is.EqualTo(IdeationStage.EssentialsKnown));
            Assert.That(Ideation.Stage(null, 1, 4), Is.EqualTo(IdeationStage.Clarifying));
            Assert.That(Ideation.Stage(null, 1, 0), Is.EqualTo(IdeationStage.WrapUp), "limite non valido: almeno 1");
        });
    }
}
