using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>Invio del messaggio (<see cref="SendPlaygroundMessage"/>) e risposta in background (<see cref="RunPlaygroundJob"/>).</summary>
public class SendPlaygroundMessageTests : PlaygroundTestContext
{
    private async Task<Result<PlaygroundProjectDetails>> SendAsync(Guid id, string content, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        var handler = new SendPlaygroundMessage.Handler(
            context, Queue, Inventory(context), new SendPlaygroundMessage.Validator(), Clock, JobOptions);
        return await handler.HandleAsync(userId ?? UserId, id, new SendPlaygroundMessage.Command(content), CancellationToken.None);
    }

    /// <summary>Invia il messaggio, lascia rispondere il portale e restituisce il progetto (o l'errore).</summary>
    private async Task<Result<PlaygroundProjectDetails>> HandleAsync(Guid id, string content, Guid? userId = null)
    {
        var sent = await SendAsync(id, content, userId);
        if (sent.IsFailure)
        {
            return sent.Error;
        }

        var run = await RunJobAsync(id);
        return run.IsFailure ? run.Error : await DetailsAsync(id);
    }

    [Test]
    public async Task Send_SavesTheMessageAndAnswersBeforeThePortal()
    {
        var project = await AddProjectAsync();
        Clock.Advance(TimeSpan.FromMinutes(1));

        var result = await SendAsync(project.Id, "Alto 30 cm");

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Messages[^1].Content, Is.EqualTo("Alto 30 cm"));
            Assert.That(result.Value.Job, Is.EqualTo(new PlaygroundJobDetails(PlaygroundJobs.Reply, PlaygroundJobs.Queued, null, Start.AddMinutes(1), 0)));
            Assert.That(result.Value.CanSendMessages, Is.False, "un messaggio alla volta");
            Assert.That(Queued(PlaygroundJobLane.Conversation), Is.EqualTo(new[] { project.Id }));
            Assert.That(Designer.Requests, Is.Empty, "il portale risponde in background");
        });
    }

    [Test]
    public async Task WhileThePortalIsReplying_IsBusy()
    {
        var project = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));

        var result = await SendAsync(project.Id, "Un altro messaggio");

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.Busy));
    }

    [Test]
    public async Task Ideation_AppendsMessagesAndProposesDraft()
    {
        var project = await AddProjectAsync();
        Designer.Replies.Enqueue(new DesignerReply("Posso generare la bozza.", true, "Faro rosso", null));
        Clock.Advance(TimeSpan.FromMinutes(5));

        var result = await HandleAsync(project.Id, "Alto 30 cm, rosso e bianco");

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Messages.Select(m => m.Content), Is.EqualTo(new[]
            {
                "Vorrei un faro", "Quanto alto?", "Alto 30 cm, rosso e bianco", "Posso generare la bozza."
            }));
            Assert.That(result.Value.IsReadyForDraft, Is.True);
            Assert.That(result.Value.Title, Is.EqualTo("Faro rosso"));
            Assert.That(result.Value.Status, Is.EqualTo(ProjectStatuses.Ideation));
            Assert.That(result.Value.UpdatedAtUtc, Is.EqualTo(Start.AddMinutes(5)));
            Assert.That(Designer.Requests.Single().Conversation.Select(m => m.Role), Is.EqualTo(new[]
            {
                PlaygroundMessageRole.User, PlaygroundMessageRole.Assistant, PlaygroundMessageRole.User
            }));
            Assert.That(Designer.Requests.Single().CurrentDraft, Is.Null);
        });
    }

    [Test]
    public async Task Brief_IsMergedSavedAndSentBackToTheDesigner()
    {
        var project = await AddProjectAsync();
        Designer.Replies.Enqueue(new DesignerReply("Rosso e bianco?", false, null, null, Brief: new DesignBrief("Faro", "alto 30 cm")));
        Designer.Replies.Enqueue(new DesignerReply("Che stile?", false, null, null, Brief: new DesignBrief(Style: "cartoon")));

        var first = await HandleAsync(project.Id, "Alto 30 cm");
        await HandleAsync(project.Id, "Non so");
        await HandleAsync(project.Id, "Ok");

        Assert.Multiple(() =>
        {
            Assert.That(first.Value.IsReadyForDraft, Is.False, "mancano i colori");
            Assert.That(Designer.Requests[0].Brief, Is.Null);
            Assert.That(Designer.Requests[1].Brief, Is.EqualTo(new DesignBrief("Faro", "alto 30 cm")));
            Assert.That(Designer.Requests[2].Brief, Is.EqualTo(new DesignBrief("Faro", "alto 30 cm", Style: "cartoon")),
                "i campi non restituiti dal portale restano decisi");
        });
    }

    [Test]
    public async Task Brief_WithTheEssentials_ProposesTheDraftEvenIfTheModelKeepsAsking()
    {
        var project = await AddProjectAsync();
        Designer.Replies.Enqueue(new DesignerReply(
            "Vuoi anche un molo?", false, null, null, Brief: new DesignBrief("Faro", "alto 30 cm", ["Red", "White"])));

        var result = await HandleAsync(project.Id, "Alto 30 cm, rosso e bianco");

        Assert.That(result.Value.IsReadyForDraft, Is.True);
    }

    [Test]
    public async Task LongConversationWithoutEssentials_ProposesTheDraftButKeepsTheChatOpen()
    {
        // L'idea iniziale è il primo messaggio dell'utente: con il quarto si propone di concludere.
        var project = await AddProjectAsync();

        await HandleAsync(project.Id, "Non saprei");
        var third = await HandleAsync(project.Id, "Boh");
        var fourth = await HandleAsync(project.Id, "Decidi tu");

        Assert.Multiple(() =>
        {
            Assert.That(third.Value.IsReadyForDraft, Is.False);
            Assert.That(fourth.Value.IsReadyForDraft, Is.True);
            Assert.That(fourth.Value.CanSendMessages, Is.True);
        });
    }

    [Test]
    public async Task Draft_RefinementUpdatesDraftAndVersion()
    {
        var project = await AddProjectAsync(WithDraft);
        var updated = FakeBuildDesigner.Draft with { Title = "Faro con molo", Colors = ["White"] };
        Designer.Replies.Enqueue(new DesignerReply("Ho aggiunto il molo.", true, "ignorato", updated));

        var result = await HandleAsync(project.Id, "Aggiungi un molo");

        Assert.Multiple(() =>
        {
            Assert.That(Designer.Requests.Single().CurrentDraft, Is.EqualTo(FakeBuildDesigner.Draft).UsingPropertiesComparer());
            Assert.That(result.Value.Draft, Is.EqualTo(updated).UsingPropertiesComparer());
            Assert.That(result.Value.DraftVersion, Is.EqualTo(2));
            Assert.That(result.Value.Title, Is.EqualTo("Faro con molo"));
            Assert.That(result.Value.CoverColorRgb, Is.EqualTo("FFFFFF"));
        });
    }

    [Test]
    public async Task Sketch_BecomesThePreviewAndIsSentBackToTheDesigner()
    {
        var project = await AddProjectAsync();
        Designer.Replies.Enqueue(new DesignerReply("Così?", true, null, null, FakeBuildDesigner.Sketch));
        Designer.Replies.Enqueue(new DesignerReply("Che colori?", true, null, null));

        var first = await HandleAsync(project.Id, "Alto 30 cm");
        var second = await HandleAsync(project.Id, "Va bene");

        Assert.Multiple(() =>
        {
            Assert.That(first.Value.PreviewVersion, Is.EqualTo(1));
            Assert.That(second.Value.PreviewVersion, Is.EqualTo(1), "senza nuovo schizzo resta l'anteprima precedente");
            Assert.That(Designer.Requests[0].Sketch, Is.Null);
            Assert.That(Designer.Requests[1].Sketch, Is.EqualTo(FakeBuildDesigner.Sketch).UsingPropertiesComparer());
        });
    }

    [Test]
    public async Task Draft_QuestionWithoutChanges_KeepsDraft()
    {
        var project = await AddProjectAsync(WithDraft);
        Designer.Replies.Enqueue(new DesignerReply("Circa 120 pezzi.", true, null, null));

        var result = await HandleAsync(project.Id, "Quanti pezzi servono?");

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.DraftVersion, Is.EqualTo(1));
            Assert.That(result.Value.Draft, Is.EqualTo(FakeBuildDesigner.Draft).UsingPropertiesComparer());
            Assert.That(result.Value.Messages[^1].Content, Is.EqualTo("Circa 120 pezzi."));
        });
    }

    [Test]
    public async Task DesignerFailure_KeepsTheMessageAndTheReplyCanBeRetried()
    {
        var project = await AddProjectAsync();
        Designer.Replies.Enqueue(DesignerErrors.InvalidResponse);
        Designer.Replies.Enqueue(new DesignerReply("Che colori?", false, null, null));

        var result = await HandleAsync(project.Id, "Ciao");
        var failed = await DetailsAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(DesignerErrors.InvalidResponse));
            Assert.That(failed.Messages[^1].Content, Is.EqualTo("Ciao"), "il messaggio non va riscritto");
            Assert.That(failed.Job!.State, Is.EqualTo(PlaygroundJobs.Failed));
            Assert.That(failed.Job.Error, Is.EqualTo(DesignerErrors.InvalidResponse.Description));
            Assert.That(failed.CanSendMessages, Is.True);
        });

        await using (var context = Database.CreateContext())
        {
            var retry = await new RetryPlaygroundJob.Handler(context, Queue, Inventory(context), Clock, JobOptions)
                .HandleAsync(UserId, project.Id, CancellationToken.None);
            Assert.That(retry.Value.Job!.State, Is.EqualTo(PlaygroundJobs.Queued));
        }

        await RunJobAsync(project.Id);
        var answered = await DetailsAsync(project.Id);
        Assert.Multiple(() =>
        {
            Assert.That(answered.Messages.Select(m => m.Content).TakeLast(2), Is.EqualTo(new[] { "Ciao", "Che colori?" }));
            Assert.That(answered.Job, Is.Null);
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

        var result = await HandleAsync(project.Id, "Aggiungi un molo");

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.Building));
            Assert.That(Designer.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task CompletedProject_IsConflict()
    {
        var project = await AddProjectAsync(Completed);

        var result = await HandleAsync(project.Id, "Ancora una modifica");

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.Completed));
    }

    [Test]
    public async Task ConversationAtLimit_IsConflict()
    {
        var project = await AddProjectAsync(p =>
        {
            while (p.Messages.Count < PlaygroundProject.MaxMessages - 1)
            {
                p.AddMessage(PlaygroundMessageRole.User, "…", Start);
            }
        });

        var result = await HandleAsync(project.Id, "Un altro messaggio");

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.ConversationTooLong));
    }

    [Test]
    public async Task OtherUsersProject_IsNotFound()
    {
        var other = await AddUserAsync("luigi");
        var project = await AddProjectAsync(userId: other.Id);

        var result = await HandleAsync(project.Id, "Ciao");

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.NotFound));
    }

    [Test]
    public async Task EmptyMessage_IsInvalid()
    {
        var project = await AddProjectAsync();

        var result = await HandleAsync(project.Id, " ");

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
    }
}
