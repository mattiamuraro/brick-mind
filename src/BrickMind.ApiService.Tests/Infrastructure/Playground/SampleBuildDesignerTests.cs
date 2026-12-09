using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground;

public class SampleBuildDesignerTests
{
    private readonly SampleBuildDesigner _designer = new();

    private static DesignRequest Request(params string[] userMessages) =>
        new(userMessages.Select(m => new DesignMessage(PlaygroundMessageRole.User, m)).ToList(), CurrentDraft: null);

    [Test]
    public async Task Reply_AsksQuestionsUntilEnoughMessages()
    {
        var first = await _designer.ReplyAsync(Request("Un castello"), CancellationToken.None);
        var second = await _designer.ReplyAsync(Request("Un castello", "Grigio, medio"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(first.Value.ReadyForDraft, Is.False);
            Assert.That(first.Value.Title, Is.EqualTo("Un castello"));
            Assert.That(second.Value.ReadyForDraft, Is.True);
            Assert.That(second.Value.Draft, Is.Null);
            Assert.That(first.Value.Sketch, Is.Null, "idea ancora vaga: nessuno schizzo");
            Assert.That(second.Value.Sketch, Is.Not.Null);
        });
    }

    [Test]
    public async Task Reply_WithDraft_AppendsRequestedChange()
    {
        var draft = new DesignDraft("Castello", "…", ["Torri"], null, 10, ["Red"]);

        var reply = await _designer.ReplyAsync(Request("Un castello", "Aggiungi un ponte") with { CurrentDraft = draft }, CancellationToken.None);

        Assert.That(reply.Value.Draft!.Features, Is.EqualTo(new[] { "Torri", "Modifica richiesta: Aggiungi un ponte" }));
    }

    [Test]
    public async Task Draft_TitleIsTruncatedIdea()
    {
        var idea = new string('a', SampleBuildDesigner.MaxTitleLength + 5);

        var draft = await _designer.DraftAsync(Request(idea), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(draft.Value.Draft.Title, Has.Length.EqualTo(SampleBuildDesigner.MaxTitleLength + 1));
            Assert.That(draft.Value.Draft.EstimatedPartCount, Is.EqualTo(SampleBuildDesigner.EstimatedPartCount));
            Assert.That(draft.Value.Draft.Summary, Does.Contain(idea));
            Assert.That(draft.Value.Sketch, Is.SameAs(SampleBuildDesigner.DefaultScene));
        });
    }

    [Test]
    public async Task Build_WithoutConstraint_DescribesTheHouse()
    {
        var model = await _designer.BuildAsync(Request("Un castello"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(model.Value.Scene, Is.SameAs(SampleBuildDesigner.DefaultScene));
            Assert.That(model.Value.Title, Is.EqualTo("Un castello"));
        });
    }

    [Test]
    public async Task Build_StartsFromTheSketch()
    {
        var sketch = new BuildScene([new SceneShape("box", 0, 0, 0, Width: 2, Depth: 2, Height: 2, Color: "Blue")]);

        var model = await _designer.BuildAsync(Request("Un castello") with { Sketch = sketch }, CancellationToken.None);

        Assert.That(model.Value.Scene, Is.SameAs(sketch));
    }

    [Test]
    public async Task Build_WithAvailableParts_UsesTheMostAbundantColor()
    {
        var request = Request("Un castello") with
        {
            AvailableParts =
            [
                new InventoryPart("3001", "Brick 2 x 4", "Red", null, null, 100),
                new InventoryPart("3020", "Plate 2 x 4", "Black", null, null, 2)
            ]
        };

        var model = await _designer.BuildAsync(request, CancellationToken.None);

        var shape = model.Value.Scene.Shapes.Single();
        Assert.Multiple(() =>
        {
            Assert.That(shape.Color, Is.EqualTo("Red"));
            Assert.That((shape.Width, shape.Depth, shape.Height), Is.EqualTo((4d, 2d, 2d)));
        });
    }
}
