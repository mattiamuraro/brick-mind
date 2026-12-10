using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>Creazione del progetto (<see cref="CreatePlaygroundProject"/>) e prima risposta in background (<see cref="RunPlaygroundJob"/>).</summary>
public class CreatePlaygroundProjectTests : PlaygroundTestContext
{
    private async Task<Result<PlaygroundProjectDetails>> CreateAsync(CreatePlaygroundProject.Command command)
    {
        await using var context = Database.CreateContext();
        var handler = new CreatePlaygroundProject.Handler(
            context, Queue, Inventory(context), new CreatePlaygroundProject.Validator(), Clock, JobOptions);
        return await handler.HandleAsync(UserId, command, CancellationToken.None);
    }

    /// <summary>Crea il progetto, lascia rispondere il portale e restituisce il progetto (o l'errore).</summary>
    private async Task<Result<PlaygroundProjectDetails>> HandleAsync(CreatePlaygroundProject.Command command)
    {
        var created = await CreateAsync(command);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var run = await RunJobAsync(created.Value.Id);
        return run.IsFailure ? run.Error : await DetailsAsync(created.Value.Id);
    }

    [Test]
    public async Task Create_SavesTheIdeaAndQueuesTheFirstReply()
    {
        var result = await CreateAsync(new CreatePlaygroundProject.Command("Vorrei un faro"));

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Messages.Select(m => m.Content), Is.EqualTo(new[] { "Vorrei un faro" }));
            Assert.That(result.Value.Job!.Kind, Is.EqualTo(PlaygroundJobs.Reply));
            Assert.That(result.Value.Job.State, Is.EqualTo(PlaygroundJobs.Queued));
            Assert.That(Queued(PlaygroundJobLane.Conversation), Is.EqualTo(new[] { result.Value.Id }));
            Assert.That(Designer.Requests, Is.Empty, "il portale risponde in background");
        });
    }

    [Test]
    public async Task SavesIdeaAndFirstReply()
    {
        Designer.Replies.Enqueue(new DesignerReply("Che dimensioni?", false, "Faro sulla scogliera", null));

        var result = await HandleAsync(new CreatePlaygroundProject.Command("  Vorrei un faro  ", HighlightMissingParts: true));

        var project = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(project.Title, Is.EqualTo("Faro sulla scogliera"));
            Assert.That(project.Status, Is.EqualTo(ProjectStatuses.Ideation));
            Assert.That(project.HighlightMissingParts, Is.True);
            Assert.That(project.UseOwnedPartsOnly, Is.False);
            Assert.That(project.IsReadyForDraft, Is.False);
            Assert.That(project.Messages.Select(m => (m.Role, m.Content)), Is.EqualTo(new[]
            {
                ("user", "Vorrei un faro"),
                ("assistant", "Che dimensioni?")
            }));
            Assert.That(project.CreatedAtUtc, Is.EqualTo(Start));
            Assert.That(Designer.Requests.Single().AvailableParts, Is.Null, "nessun vincolo sui pezzi");
            Assert.That(project.PreviewVersion, Is.Zero, "idea ancora vaga: nessuna anteprima");
        });

        await using var context = Database.CreateContext();
        Assert.That(await context.PlaygroundProjects.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task ConcreteIdea_HasAPreviewFromTheFirstReply()
    {
        Designer.Replies.Enqueue(new DesignerReply("Ecco un'idea.", true, "Faro", null, FakeBuildDesigner.Sketch));

        var result = await HandleAsync(new CreatePlaygroundProject.Command("Un faro bianco alto 30 cm su base blu"));

        Assert.That(result.Value.PreviewVersion, Is.EqualTo(1));
    }

    [Test]
    public async Task WithoutSuggestedTitle_UsesFirstLineOfIdea()
    {
        var idea = "Un'astronave da esposizione con " + new string('x', 80) + "\nseconda riga";

        var result = await HandleAsync(new CreatePlaygroundProject.Command(idea));

        Assert.That(result.Value.Title, Is.EqualTo(CreatePlaygroundProject.Handler.ProvisionalTitle(idea)));
        Assert.That(result.Value.Title, Has.Length.EqualTo(CreatePlaygroundProject.ProvisionalTitleLength + 1).And.EndsWith("…"));
    }

    [Test]
    public async Task UseOwnedPartsOnly_SendsInventoryToDesigner()
    {
        await AddOwnedSetAsync("1-1", 2, CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 5, false, null));

        await HandleAsync(new CreatePlaygroundProject.Command("Con i miei pezzi", UseOwnedPartsOnly: true));

        var available = Designer.Requests.Single().AvailableParts!;
        Assert.That(available.Single(), Is.EqualTo(new InventoryPart("3001", "Brick 2 x 4", "Red", "C91A09", null, 10)));
    }

    [Test]
    public async Task DesignerFailure_KeepsTheProjectWithTheIdeaReadyToRetry()
    {
        Designer.Replies.Enqueue(DesignerErrors.Unavailable);

        var result = await HandleAsync(new CreatePlaygroundProject.Command("Un treno"));

        await using var context = Database.CreateContext();
        var saved = await context.PlaygroundProjects.Include(p => p.Messages).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(DesignerErrors.Unavailable));
            Assert.That(saved.Messages.Single().Content, Is.EqualTo("Un treno"));
            Assert.That(saved.JobState, Is.EqualTo(BrickMind.Data.Playground.PlaygroundJobState.Failed));
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task EmptyIdea_IsInvalid(string idea)
    {
        var result = await HandleAsync(new CreatePlaygroundProject.Command(idea));

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(result.Error.ValidationErrors, Does.ContainKey("Idea"));
            Assert.That(Designer.Requests, Is.Empty);
        });
    }

    [Test]
    public void Validator_RejectsTooLongIdea()
    {
        var result = new CreatePlaygroundProject.Validator().Validate(
            new CreatePlaygroundProject.Command(new string('a', CreatePlaygroundProject.MessageMaxLength + 1)));

        Assert.That(result.IsValid, Is.False);
    }
}
