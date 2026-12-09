using BrickMind.ApiService.Domain.Playground;

namespace BrickMind.ApiService.Tests.Domain.Playground;

public class DesignChecksTests
{
    private static readonly DesignDraft Draft = new(
        "Tazza", "Una tazza.", [], null, 50, ["Black"],
        [
            new DesignElement("corpo", "Corpo cilindrico", "Black"),
            new DesignElement("manico", "Manico laterale", "Reddish Brown"),
            new DesignElement("logo", "Croce gialla", "Yellow")
        ]);

    private static BuildScene Scene(params SceneComponent[] components) => new([], Components: components);

    [Test]
    public void SceneWithEveryElement_HasNoProblems()
    {
        var scene = Scene(
            new SceneComponent("cylinder", "Corpo", "Black", Radius: 4, Height: 8),
            new SceneComponent("handle", "manico", "Reddish Brown", On: "corpo"),
            new SceneComponent("decal", "logo", "yellow", On: "corpo"));

        Assert.That(DesignChecks.Compare(Draft, scene), Is.Empty);
    }

    [Test]
    public void MissingElementsAndColors_AreReported()
    {
        var scene = Scene(
            new SceneComponent("cylinder", "corpo", "Black", Radius: 4, Height: 8),
            new SceneComponent("handle", "manico", "Black", On: "corpo"));

        var problems = DesignChecks.Compare(Draft, scene);

        Assert.Multiple(() =>
        {
            Assert.That(problems, Has.Count.EqualTo(2));
            Assert.That(problems[0], Does.Contain("\"manico\" must be Reddish Brown"));
            Assert.That(problems[1], Does.Contain("\"logo\"").And.Contain("is missing"));
            Assert.That(DesignChecks.Feedback(problems, scene), Does.Contain("does not match the approved draft")
                .And.Contain("\"type\":\"handle\""));
        });
    }

    [Test]
    public void DraftWithoutDesignSheet_IsNotChecked()
    {
        var draft = Draft with { Elements = null };

        Assert.That(DesignChecks.Compare(draft, new BuildScene([])), Is.Empty);
    }

    [Test]
    public void SceneColors_IncludeShapesComponentsWheelsAndBase()
    {
        var scene = new BuildScene(
            [new SceneShape("box", 0, 0, 0, 1, 1, 1, Color: "Red")],
            BaseColor: "Green",
            Components: [new SceneComponent("wheels", On: "auto"), new SceneComponent("block", Color: "White")]);

        Assert.That(scene.Colors(), Is.EquivalentTo(new[] { "Red", "Green", "Black", "White" }));
    }
}
