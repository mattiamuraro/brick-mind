using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Playground;
using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>Anteprima del risultato durante ideazione e bozza.</summary>
public class GetPlaygroundPreviewImageTests : PlaygroundTestContext
{
    private async Task<Result<string>> ImageAsync(Guid id, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new GetPlaygroundPreviewImage.Handler(context, Engine, Inventory(context), Images)
            .HandleAsync(new GetPlaygroundPreviewImage.Query(userId ?? UserId, id), CancellationToken.None);
    }

    private static void WithSketch(PlaygroundProject project) =>
        project.SetPreview(DesignJson.Serialize(FakeBuildDesigner.Sketch), Start);

    [Test]
    public async Task DrawsTheLatestSketchWithTheEngine()
    {
        var project = await AddProjectAsync(WithSketch);

        var result = await ImageAsync(project.Id);

        var request = Engine.Previews.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(FakeBuildEngine.Svg));
            Assert.That(request.Title, Is.EqualTo("Faro, anteprima"));
            Assert.That(request.Scene, Is.EqualTo(FakeBuildDesigner.Sketch).UsingPropertiesComparer());
            Assert.That(request.Inventory, Is.Null, "nessun vincolo sui pezzi");
            Assert.That(request.Mode, Is.EqualTo(BuildEngineModes.Repair));
        });
    }

    [Test]
    public async Task UseOwnedPartsOnly_DrawsTheSketchWithTheUsersParts()
    {
        await AddOwnedSetAsync("1-1", 1, CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 6, false, null));
        var project = await AddProjectAsync(WithSketch, useOwnedPartsOnly: true);

        await ImageAsync(project.Id);

        Assert.That(Engine.Previews.Single().Inventory, Is.EqualTo(new[] { new EngineInventoryItem("3001", "Red", 6) }));
    }

    [Test]
    public async Task SameSketch_IsDrawnOnce_NewSketchOrTitleIsDrawnAgain()
    {
        var project = await AddProjectAsync(WithSketch);
        await ImageAsync(project.Id);
        await ImageAsync(project.Id);
        Assert.That(Engine.Previews, Has.Count.EqualTo(1));

        await using (var context = Database.CreateContext())
        {
            var saved = await context.PlaygroundProjects.FindAsync(project.Id);
            saved!.SetPreview(DesignJson.Serialize(FakeBuildDesigner.Sketch), Start);
            await context.SaveChangesAsync();
        }

        await ImageAsync(project.Id);
        Assert.That(Engine.Previews, Has.Count.EqualTo(2), "nuova versione dello schizzo");

        await using (var context = Database.CreateContext())
        {
            var saved = await context.PlaygroundProjects.FindAsync(project.Id);
            saved!.Rename("Faro bianco", Start);
            await context.SaveChangesAsync();
        }

        await ImageAsync(project.Id);
        Assert.That(Engine.Previews.Last().Title, Is.EqualTo("Faro bianco, anteprima"));
    }

    [Test]
    public async Task UseOwnedPartsOnly_NewPartsInTheCollection_DrawAgain()
    {
        await AddOwnedSetAsync("1-1", 1, CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 6, false, null));
        var project = await AddProjectAsync(WithSketch, useOwnedPartsOnly: true);
        await ImageAsync(project.Id);
        await ImageAsync(project.Id);

        await AddOwnedSetAsync("2-1", 1, CatalogSetPart.Create("3020", "Plate 2 x 4", "Black", "05131D", 2, false, null));
        await ImageAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(Engine.Previews, Has.Count.EqualTo(2));
            Assert.That(Engine.Previews.Last().Inventory, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task WithoutSketch_IsNotFound()
    {
        var project = await AddProjectAsync(WithDraft);

        var result = await ImageAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.PreviewUnavailable));
            Assert.That(Engine.Previews, Is.Empty);
        });
    }

    [Test]
    public async Task EngineErrors_AreReturned()
    {
        var project = await AddProjectAsync(WithSketch);
        Engine.PreviewResult = BuildEngineErrors.NothingToPreview;

        var result = await ImageAsync(project.Id);

        Assert.That(result.Error, Is.EqualTo(BuildEngineErrors.NothingToPreview));
    }

    [Test]
    public async Task OtherUsersProject_IsNotFound()
    {
        var project = await AddProjectAsync(WithSketch);
        var other = await AddUserAsync("luigi");

        var result = await ImageAsync(project.Id, other.Id);

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.NotFound));
    }
}
