using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>Richiesta della bozza (<see cref="GeneratePlaygroundDraft"/>) e preparazione in background (<see cref="RunPlaygroundJob"/>).</summary>
public class GeneratePlaygroundDraftTests : PlaygroundTestContext
{
    private async Task<Result<PlaygroundProjectDetails>> RequestAsync(Guid id)
    {
        await using var context = Database.CreateContext();
        var handler = new GeneratePlaygroundDraft.Handler(context, Queue, Inventory(context), Clock, JobOptions);
        return await handler.HandleAsync(UserId, id, CancellationToken.None);
    }

    private async Task<Result<PlaygroundProjectDetails>> HandleAsync(Guid id)
    {
        var requested = await RequestAsync(id);
        if (requested.IsFailure)
        {
            return requested.Error;
        }

        var run = await RunJobAsync(id);
        return run.IsFailure ? run.Error : await DetailsAsync(id);
    }

    [Test]
    public async Task Request_QueuesTheDraftInTheConversationLane()
    {
        var project = await AddProjectAsync();

        var result = await RequestAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Job!.Kind, Is.EqualTo(PlaygroundJobs.Draft));
            Assert.That(result.Value.Job.State, Is.EqualTo(PlaygroundJobs.Queued));
            Assert.That(result.Value.DraftVersion, Is.Zero);
            Assert.That(Queued(PlaygroundJobLane.Conversation), Is.EqualTo(new[] { project.Id }));
            Assert.That(Designer.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task Ideation_CreatesFirstDraftAndAnnouncesIt()
    {
        var project = await AddProjectAsync();

        var result = await HandleAsync(project.Id);

        var details = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(details.Status, Is.EqualTo(ProjectStatuses.Draft));
            Assert.That(details.DraftVersion, Is.EqualTo(1));
            Assert.That(details.Draft, Is.EqualTo(FakeBuildDesigner.Draft).UsingPropertiesComparer());
            Assert.That(details.PartCount, Is.EqualTo(120));
            Assert.That(details.CoverColorRgb, Is.EqualTo("C91A09"), "primo colore noto della bozza");
            Assert.That(details.IsReadyForDraft, Is.True);
            Assert.That(details.PreviewVersion, Is.EqualTo(1), "la bozza arriva con il suo schizzo");
            Assert.That(details.Messages[^1].Role, Is.EqualTo("assistant"));
            Assert.That(details.Messages[^1].Content, Is.EqualTo(
                RunPlaygroundJob.Handler.DraftAnnouncement(1, FakeBuildDesigner.Draft)));
            Assert.That(details.Job, Is.Null);
        });
    }

    [Test]
    public async Task ExistingDraft_IsRegeneratedFromCurrentOne()
    {
        var project = await AddProjectAsync(WithDraft);

        var result = await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(Designer.Requests.Single().CurrentDraft, Is.EqualTo(FakeBuildDesigner.Draft).UsingPropertiesComparer());
            Assert.That(result.Value.DraftVersion, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task DraftWithoutSketch_KeepsThePreviousPreview()
    {
        var project = await AddProjectAsync(p => p.SetPreview(DesignJson.Serialize(FakeBuildDesigner.Sketch), Start));
        Designer.Drafts.Enqueue(new DraftProposal(FakeBuildDesigner.Draft));

        var result = await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.PreviewVersion, Is.EqualTo(1));
            Assert.That(Designer.Requests.Single().Sketch, Is.EqualTo(FakeBuildDesigner.Sketch).UsingPropertiesComparer());
        });
    }

    [Test]
    public async Task DuringTheBuild_IsConflict()
    {
        var project = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start);
        });

        var result = await HandleAsync(project.Id);

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.Building));
    }

    [Test]
    public async Task CompletedProject_IsConflict()
    {
        var project = await AddProjectAsync(Completed);

        var result = await HandleAsync(project.Id);

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.Completed));
    }

    [Test]
    public async Task DesignerFailure_LeavesProjectUnchanged()
    {
        var project = await AddProjectAsync();
        Designer.Drafts.Enqueue(DesignerErrors.Unavailable);

        var result = await HandleAsync(project.Id);

        await using var context = Database.CreateContext();
        var saved = await context.PlaygroundProjects.FindAsync(project.Id);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(DesignerErrors.Unavailable));
            Assert.That(saved!.DraftVersion, Is.Zero);
            Assert.That(saved.DraftJson, Is.Null);
            Assert.That(saved.JobState, Is.EqualTo(PlaygroundJobState.Failed));
        });
    }

    [Test]
    public async Task UnknownProject_IsNotFound()
    {
        var result = await HandleAsync(Guid.NewGuid());

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.NotFound));
    }
}
