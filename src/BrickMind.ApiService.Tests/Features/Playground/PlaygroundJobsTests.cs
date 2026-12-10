using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>
/// Lavori del portale in background: annullamento (<see cref="CancelPlaygroundJob"/>), nuovo tentativo
/// (<see cref="RetryPlaygroundJob"/>), elenco seguito dal client (<see cref="ListPlaygroundJobs"/>) e posizione in coda.
/// </summary>
public class PlaygroundJobsTests : PlaygroundTestContext
{
    private async Task<Result<PlaygroundProjectDetails>> CancelAsync(Guid id, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new CancelPlaygroundJob.Handler(context, Queue, Inventory(context), Clock)
            .HandleAsync(userId ?? UserId, id, CancellationToken.None);
    }

    private async Task<Result<PlaygroundProjectDetails>> RetryAsync(Guid id)
    {
        await using var context = Database.CreateContext();
        return await new RetryPlaygroundJob.Handler(context, Queue, Inventory(context), Clock, JobOptions)
            .HandleAsync(UserId, id, CancellationToken.None);
    }

    private async Task<ListPlaygroundJobs.Response> ListAsync(string? after = null, TimeSpan? maxWait = null)
    {
        await using var context = Database.CreateContext();
        return await new ListPlaygroundJobs.Handler(context, Queue, TimeProvider.System)
            .HandleAsync(UserId, after, maxWait ?? TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    /// <summary>Avvia il lavoro come il servizio in background e attende che il portale riceva la richiesta.</summary>
    private async Task<Task<Result>> StartSlowReplyAsync(Guid projectId, bool registerInQueue = true)
    {
        Designer.ReplyGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = Task.Run(async () =>
        {
            await using var context = Database.CreateContext();
            if (!registerInQueue)
            {
                return await Runner(context).HandleAsync(projectId, CancellationToken.None);
            }

            using var job = Queue.Start(projectId, CancellationToken.None);
            return await Runner(context).HandleAsync(projectId, job.Token);
        });
        await Designer.ReplyStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        return running;
    }

    [Test]
    public async Task Cancel_QueuedJob_ReopensTheConversationAndTheWorkerSkipsIt()
    {
        var project = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Draft, Start));

        var cancelled = await CancelAsync(project.Id);
        var run = await RunJobAsync(project.Id);

        Assert.Multiple(async () =>
        {
            Assert.That(cancelled.Value.Job, Is.Null);
            Assert.That(cancelled.Value.CanSendMessages, Is.True);
            Assert.That(run.IsSuccess, Is.True);
            Assert.That(Designer.Requests, Is.Empty, "il lavoro annullato non viene eseguito");
            Assert.That((await DetailsAsync(project.Id)).DraftVersion, Is.Zero);
        });
    }

    [Test]
    public async Task Cancel_RunningJob_StopsTheModelAndDiscardsTheReply()
    {
        var project = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));
        var running = await StartSlowReplyAsync(project.Id);

        var cancelled = await CancelAsync(project.Id);

        Assert.That(async () => await running, Throws.InstanceOf<OperationCanceledException>(), "il modello viene interrotto");
        var details = await DetailsAsync(project.Id);
        Assert.Multiple(() =>
        {
            Assert.That(cancelled.Value.Job, Is.Null);
            Assert.That(details.Job, Is.Null);
            Assert.That(details.Messages, Has.Count.EqualTo(2), "nessuna risposta aggiunta");
        });
    }

    [Test]
    public async Task Cancel_WhileTheReplyIsBeingSaved_TheCancellationWins()
    {
        // Il modello risponde comunque: il salvataggio del servizio trova il lavoro già annullato.
        var project = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));
        Designer.ReplyHonorsCancellation = false;
        var running = await StartSlowReplyAsync(project.Id, registerInQueue: false);

        await CancelAsync(project.Id);
        Designer.ReplyGate!.SetResult();
        var result = await running;

        var details = await DetailsAsync(project.Id);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(details.Job, Is.Null);
            Assert.That(details.Messages, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task Cancel_FailedJob_DismissesTheError()
    {
        var project = await AddProjectAsync(p =>
        {
            p.RequestJob(PlaygroundJobKind.Reply, Start);
            p.StartJob(Start);
            p.FailJob("Il progettista non risponde.", Start);
        });

        var result = await CancelAsync(project.Id);

        Assert.That(result.Value.Job, Is.Null);
    }

    [Test]
    public async Task Cancel_WithoutAJob_IsConflict()
    {
        var project = await AddProjectAsync();

        var none = await CancelAsync(project.Id);
        var other = await CancelAsync(project.Id, (await AddUserAsync("luigi")).Id);

        Assert.Multiple(() =>
        {
            Assert.That(none.Error, Is.EqualTo(PlaygroundErrors.NoJob));
            Assert.That(other.Error, Is.EqualTo(PlaygroundErrors.NotFound));
        });
    }

    [Test]
    public async Task Retry_RequiresAFailedJob()
    {
        var idle = await AddProjectAsync();
        var busy = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));

        var first = await RetryAsync(idle.Id);
        var second = await RetryAsync(busy.Id);

        Assert.Multiple(() =>
        {
            Assert.That(first.Error, Is.EqualTo(PlaygroundErrors.NothingToRetry));
            Assert.That(second.Error, Is.EqualTo(PlaygroundErrors.NothingToRetry));
            Assert.That(Queued(PlaygroundJobLane.Conversation), Is.Empty);
        });
    }

    [Test]
    public async Task Retry_FailedBuild_GoesBackToTheBuildLane()
    {
        var project = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start);
            p.StartJob(Start);
            p.FailJob("Il motore non risponde.", Start);
        });
        Clock.Advance(TimeSpan.FromMinutes(3));

        var result = await RetryAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Job, Is.EqualTo(new PlaygroundJobDetails(PlaygroundJobs.Build, PlaygroundJobs.Queued, null, Start.AddMinutes(3), 0)));
            Assert.That(Queued(PlaygroundJobLane.Build), Is.EqualTo(new[] { project.Id }));
        });
    }

    [Test]
    public async Task JobsAhead_CountsEarlierJobsOfTheSameLaneOfEveryUser()
    {
        var other = await AddUserAsync("luigi");
        await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start.AddMinutes(5));
            p.StartJob(Start.AddMinutes(5));
        }, userId: other.Id);
        await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start.AddMinutes(1));
        }, userId: other.Id);
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start), userId: other.Id);
        var mine = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start.AddMinutes(2));
        });
        var reply = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start.AddMinutes(3)));

        var build = await DetailsAsync(mine.Id);
        var conversation = await DetailsAsync(reply.Id);

        Assert.Multiple(() =>
        {
            // Davanti: la generazione in corso (anche se richiesta dopo) e quella in coda da prima.
            Assert.That(build.Job!.JobsAhead, Is.EqualTo(2));
            Assert.That(conversation.Job!.JobsAhead, Is.EqualTo(1), "le risposte hanno una coda separata");
        });
    }

    [Test]
    public async Task ListJobs_ReturnsTheUsersActiveAndFailedJobs()
    {
        var replying = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start), title: "Treno");
        var failed = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start.AddMinutes(1));
            p.StartJob(Start.AddMinutes(1));
            p.FailJob("Il motore non risponde.", Start.AddMinutes(2));
        }, title: "Faro");
        await AddProjectAsync(title: "Castello");
        // Di un altro utente: non compare, ma è in coda prima della risposta del "Treno".
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start.AddMinutes(-1)), userId: (await AddUserAsync("luigi")).Id);

        var result = await ListAsync();

        Assert.That(result.Items, Is.EqualTo(new[]
        {
            new ListPlaygroundJobs.Item(replying.Id, "Treno", PlaygroundJobs.Reply, PlaygroundJobs.Queued, null, Start, 1),
            new ListPlaygroundJobs.Item(failed.Id, "Faro", PlaygroundJobs.Build, PlaygroundJobs.Failed, "Il motore non risponde.", Start.AddMinutes(1), null)
        }));
    }

    [Test]
    public async Task Delete_StopsTheRunningJob()
    {
        var project = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));
        var running = await StartSlowReplyAsync(project.Id);

        await using (var context = Database.CreateContext())
        {
            await new DeletePlaygroundProject.Handler(context, Queue)
                .HandleAsync(new DeletePlaygroundProject.Command(UserId, project.Id), CancellationToken.None);
        }

        Assert.That(async () => await running, Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task ListJobs_WithTheKnownVersion_WaitsForTheNextChange()
    {
        var project = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));
        var first = await ListAsync();

        var waiting = ListAsync(first.Version);
        await Task.Delay(100);
        Assert.That(waiting.IsCompleted, Is.False, "nessun cambiamento: la risposta attende");

        // Il primo cambiamento è l'inizio del lavoro: chi attende viene svegliato subito.
        await RunJobAsync(project.Id);
        var next = await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        // Chi attende può rileggere lo stato quando il lavoro (velocissimo nei test) è già concluso:
        // in quel caso la risposta è già quella finale e un'altra attesa durerebbe fino alla scadenza.
        var done = next.Items.Count == 0 ? next : await ListAsync(next.Version).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(next.Version, Is.Not.EqualTo(first.Version));
            Assert.That(done.Items, Is.Empty, "la risposta è arrivata");
        });
    }

    [Test]
    public async Task ListJobs_WithAnOldVersion_AnswersImmediately_AndTheWaitHasALimit()
    {
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));
        var current = await ListAsync();

        var stale = await ListAsync("vecchia").WaitAsync(TimeSpan.FromSeconds(1));
        var timedOut = await ListAsync(current.Version, TimeSpan.FromMilliseconds(200)).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(stale.Version, Is.EqualTo(current.Version));
            Assert.That(timedOut.Version, Is.EqualTo(current.Version), "allo scadere risponde con lo stato attuale");
        });
    }

    [Test]
    public async Task ListJobs_OtherUsersJobs_DoNotWakeTheWait_OwnChangesDo()
    {
        var mine = await AddProjectAsync(p =>
        {
            p.RequestJob(PlaygroundJobKind.Reply, Start);
            p.StartJob(Start);
            p.FailJob("errore", Start);
        });
        var other = await AddUserAsync("luigi");
        var theirs = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start), userId: other.Id);
        var first = await ListAsync();

        var waiting = ListAsync(first.Version, TimeSpan.FromSeconds(10));
        await RunJobAsync(theirs.Id);
        await Task.Delay(200);
        Assert.That(waiting.IsCompleted, Is.False, "i lavori di un altro utente non riguardano questo elenco");

        await RetryAsync(mine.Id);
        var next = await waiting.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(next.Items.Single().State, Is.EqualTo(PlaygroundJobs.Queued));
    }

    [Test]
    public async Task ListJobs_WithAQueuedJob_WakesWhenTheQueueAdvances()
    {
        var other = await AddUserAsync("luigi");
        var ahead = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start), userId: other.Id);
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start.AddMinutes(1)));
        var first = await ListAsync();
        Assert.That(first.Items.Single().JobsAhead, Is.EqualTo(1));

        var waiting = ListAsync(first.Version, TimeSpan.FromSeconds(10));
        await RunJobAsync(ahead.Id);
        var next = await waiting.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(next.Items.Single().JobsAhead, Is.Zero);
    }

    [Test]
    public async Task Builds_GiveWayToConversationJobs()
    {
        var project = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start);
        });
        Queue.Enqueue(Guid.NewGuid(), UserId, PlaygroundJobKind.Reply);

        var build = RunJobAsync(project.Id);
        await Task.Delay(200);
        Assert.Multiple(() =>
        {
            Assert.That(build.IsCompleted, Is.False);
            Assert.That(Designer.Requests, Is.Empty, "la generazione aspetta la risposta in coda");
        });

        Queued(PlaygroundJobLane.Conversation);
        Queue.NotifyChanged();
        var result = await build.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(result.IsSuccess, Is.True);
    }
}
