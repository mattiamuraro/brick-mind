using System.Text;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Tests.TestDoubles;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>Immagini dei passi e download LDraw del progetto completo.</summary>
public class PlaygroundBuildFilesTests : PlaygroundTestContext
{
    private async Task<BrickMind.ApiService.Shared.Result<string>> ImageAsync(Guid id, int? step, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new GetPlaygroundBuildImage.Handler(context, Engine)
            .HandleAsync(new GetPlaygroundBuildImage.Query(userId ?? UserId, id, step), CancellationToken.None);
    }

    private async Task<BrickMind.ApiService.Shared.Result<DownloadPlaygroundModel.ModelFile>> DownloadAsync(Guid id, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new DownloadPlaygroundModel.Handler(context)
            .HandleAsync(new DownloadPlaygroundModel.Query(userId ?? UserId, id), CancellationToken.None);
    }

    [Test]
    public async Task Image_RendersTheRequestedStepWithAllPlacements()
    {
        var project = await AddProjectAsync(Completed);

        var result = await ImageAsync(project.Id, 2);

        var render = Engine.Renders.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(FakeBuildEngine.Svg));
            Assert.That(render.Step, Is.EqualTo(2));
            Assert.That(render.Title, Is.EqualTo("Faro, passo 2"));
            Assert.That(render.Placements, Has.Count.EqualTo(7));
        });
    }

    [Test]
    public async Task Image_WithoutStep_RendersTheFinishedModel()
    {
        var project = await AddProjectAsync(Completed);

        await ImageAsync(project.Id, null);

        Assert.Multiple(() =>
        {
            Assert.That(Engine.Renders.Single().Step, Is.Null);
            Assert.That(Engine.Renders.Single().Title, Is.EqualTo("Faro"));
        });
    }

    [Test]
    public async Task Image_UnknownStep_IsNotFound()
    {
        var project = await AddProjectAsync(Completed);

        var result = await ImageAsync(project.Id, 4);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.StepNotFound));
            Assert.That(Engine.Renders, Is.Empty);
        });
    }

    [Test]
    public async Task Image_EngineUnavailable_IsReturned()
    {
        var project = await AddProjectAsync(Completed);
        Engine.RenderResult = BuildEngineErrors.Unavailable;

        var result = await ImageAsync(project.Id, 1);

        Assert.That(result.Error, Is.EqualTo(BuildEngineErrors.Unavailable));
    }

    [Test]
    public async Task ProjectWithoutModel_HasNoImageNorFile()
    {
        var draft = await AddProjectAsync(WithDraft);
        // Progetto completato prima del motore di costruzione: solo passi e distinta.
        var legacy = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.Complete(DesignJson.Serialize(FakeBuildDesigner.Plan with { Placements = null, LDraw = null }), "Faro", 7, null, Start);
        });

        Assert.Multiple(async () =>
        {
            Assert.That((await ImageAsync(draft.Id, null)).Error, Is.EqualTo(PlaygroundErrors.ModelUnavailable));
            Assert.That((await ImageAsync(legacy.Id, 1)).Error, Is.EqualTo(PlaygroundErrors.ModelUnavailable));
            Assert.That((await DownloadAsync(legacy.Id)).Error, Is.EqualTo(PlaygroundErrors.ModelUnavailable));
        });
    }

    [Test]
    public async Task OtherUsersProject_IsNotFound()
    {
        var project = await AddProjectAsync(Completed);
        var other = await AddUserAsync("luigi");

        Assert.Multiple(async () =>
        {
            Assert.That((await ImageAsync(project.Id, 1, other.Id)).Error, Is.EqualTo(PlaygroundErrors.NotFound));
            Assert.That((await DownloadAsync(project.Id, other.Id)).Error, Is.EqualTo(PlaygroundErrors.NotFound));
        });
    }

    [Test]
    public async Task Download_ReturnsTheLDrawFileNamedAfterTheProject()
    {
        var project = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.Complete(DesignJson.Serialize(FakeBuildDesigner.Plan with { Title = "Faro sulla scogliera" }), "Faro", 7, null, Start);
        });

        var result = await DownloadAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.FileName, Is.EqualTo("faro-sulla-scogliera.ldr"));
            Assert.That(Encoding.UTF8.GetString(result.Value.Content), Is.EqualTo(FakeBuildDesigner.Plan.LDraw));
        });
    }

    [TestCase("Città d'acqua", "citta-dacqua.ldr")]
    [TestCase("  Nave -- pirata  ", "nave-pirata.ldr")]
    [TestCase("???", "modello.ldr")]
    public void FileName_IsASafeSlug(string title, string expected) =>
        Assert.That(DownloadPlaygroundModel.Handler.FileName(title), Is.EqualTo(expected));
}
