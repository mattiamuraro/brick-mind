using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>
/// Limite ai lavori del portale in attesa o in corso per utente (<c>Playground:MaxActiveJobsPerUser</c>):
/// un solo utente non deve poter occupare la coda del modello locale.
/// </summary>
public class PlaygroundJobQuotaTests : PlaygroundTestContext
{
    [SetUp]
    public void LimitJobs() => JobSettings.MaxActiveJobsPerUser = 2;

    private async Task<Result<PlaygroundProjectDetails>> CreateAsync(Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new CreatePlaygroundProject.Handler(
                context, Queue, Inventory(context), new CreatePlaygroundProject.Validator(), Clock, JobOptions)
            .HandleAsync(userId ?? UserId, new CreatePlaygroundProject.Command("Vorrei un faro"), CancellationToken.None);
    }

    private async Task<Result<PlaygroundProjectDetails>> SendAsync(Guid id)
    {
        await using var context = Database.CreateContext();
        return await new SendPlaygroundMessage.Handler(
                context, Queue, Inventory(context), new SendPlaygroundMessage.Validator(), Clock, JobOptions)
            .HandleAsync(UserId, id, new SendPlaygroundMessage.Command("Alto 30 cm"), CancellationToken.None);
    }

    private async Task<Result<PlaygroundProjectDetails>> DraftAsync(Guid id)
    {
        await using var context = Database.CreateContext();
        return await new GeneratePlaygroundDraft.Handler(context, Queue, Inventory(context), Clock, JobOptions)
            .HandleAsync(UserId, id, CancellationToken.None);
    }

    private async Task<Result<PlaygroundProjectDetails>> BuildAsync(Guid id)
    {
        await using var context = Database.CreateContext();
        return await new GeneratePlaygroundBuild.Handler(context, Queue, Inventory(context), Clock, JobOptions)
            .HandleAsync(UserId, id, CancellationToken.None);
    }

    private async Task<Result<PlaygroundProjectDetails>> RetryAsync(Guid id)
    {
        await using var context = Database.CreateContext();
        return await new RetryPlaygroundJob.Handler(context, Queue, Inventory(context), Clock, JobOptions)
            .HandleAsync(UserId, id, CancellationToken.None);
    }

    /// <summary>Riempie il limite dell'utente con lavori in attesa e in corso.</summary>
    private async Task FillQuotaAsync()
    {
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));
        await AddProjectAsync(p =>
        {
            p.RequestJob(PlaygroundJobKind.Draft, Start);
            p.StartJob(Start);
        });
    }

    private static void AssertTooManyJobs(Result result)
    {
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("Playground.TooManyJobs"));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.TooManyRequests));
        });
    }

    [Test]
    public async Task Create_AtTheLimit_IsRejectedAndSavesNothing()
    {
        await FillQuotaAsync();

        var result = await CreateAsync();

        AssertTooManyJobs(result);
        await using var context = Database.CreateContext();
        Assert.That(await context.PlaygroundProjects.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Create_BelowTheLimit_QueuesTheReply()
    {
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));

        var result = await CreateAsync();

        Assert.That(result.Value.Job!.State, Is.EqualTo(PlaygroundJobs.Queued));
    }

    [Test]
    public async Task OtherUsersJobs_DoNotCount()
    {
        var other = await AddUserAsync("luigi");
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start), userId: other.Id);
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start), userId: other.Id);

        var result = await CreateAsync();

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task FailedJobs_DoNotCount()
    {
        await AddProjectAsync(p =>
        {
            p.RequestJob(PlaygroundJobKind.Reply, Start);
            p.StartJob(Start);
            p.FailJob("errore", Start);
        });
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));

        var result = await CreateAsync();

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Message_AtTheLimit_IsRejectedAndNotSaved()
    {
        var project = await AddProjectAsync();
        await FillQuotaAsync();

        var result = await SendAsync(project.Id);

        AssertTooManyJobs(result);
        var details = await DetailsAsync(project.Id);
        Assert.Multiple(() =>
        {
            Assert.That(details.Messages, Has.Count.EqualTo(2), "il messaggio non è salvato");
            Assert.That(details.Job, Is.Null);
        });
    }

    [Test]
    public async Task Draft_AtTheLimit_IsRejected()
    {
        var project = await AddProjectAsync();
        await FillQuotaAsync();

        AssertTooManyJobs(await DraftAsync(project.Id));
    }

    [Test]
    public async Task Build_AtTheLimit_IsRejected()
    {
        var project = await AddProjectAsync(WithDraft);
        await FillQuotaAsync();

        AssertTooManyJobs(await BuildAsync(project.Id));
    }

    [Test]
    public async Task Retry_AtTheLimit_IsRejectedAndTheFailureStays()
    {
        var project = await AddProjectAsync(p =>
        {
            p.RequestJob(PlaygroundJobKind.Reply, Start);
            p.StartJob(Start);
            p.FailJob("errore", Start);
        });
        await FillQuotaAsync();

        var result = await RetryAsync(project.Id);

        AssertTooManyJobs(result);
        Assert.That((await DetailsAsync(project.Id)).Job!.State, Is.EqualTo(PlaygroundJobs.Failed));
    }

    [Test]
    public async Task ZeroLimit_DisablesTheCheck()
    {
        JobSettings.MaxActiveJobsPerUser = 0;
        await FillQuotaAsync();
        await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));

        var result = await CreateAsync();

        Assert.That(result.IsSuccess, Is.True);
    }
}
