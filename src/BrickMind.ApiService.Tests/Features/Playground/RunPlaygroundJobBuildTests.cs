using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Sets;
using BrickMind.Data;
using BrickMind.Data.Playground;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>
/// Richiesta del progetto completo (<see cref="GeneratePlaygroundBuild"/>) seguita dall'esecuzione in background
/// (<see cref="RunPlaygroundJob"/>), come avviene nell'applicazione.
/// </summary>
public class RunPlaygroundJobBuildTests : PlaygroundTestContext
{
    /// <summary>Richiede la generazione, la esegue e restituisce il progetto (o l'errore della generazione).</summary>
    private async Task<Result<PlaygroundProjectDetails>> HandleAsync(Guid id, int maxAttempts = 3)
    {
        await using (var context = Database.CreateContext())
        {
            var requested = await new GeneratePlaygroundBuild.Handler(context, Queue, Inventory(context), Clock, JobOptions)
                .HandleAsync(UserId, id, CancellationToken.None);
            if (requested.IsFailure)
            {
                return requested.Error;
            }
        }

        var run = await RunJobAsync(id, maxAttempts);
        return run.IsFailure ? run.Error : await DetailsAsync(id);
    }

    [Test]
    public async Task Draft_GeneratesProjectVerifiedByTheEngine()
    {
        var project = await AddProjectAsync(WithDraft);

        var result = await HandleAsync(project.Id);

        var details = result.Value;
        var request = Engine.Requests.Single();
        Assert.Multiple(() =>
        {
            Assert.That(details.Status, Is.EqualTo(ProjectStatuses.Completed));
            Assert.That(details.Job, Is.Null, "generazione conclusa");
            Assert.That(details.CanSendMessages, Is.False);
            Assert.That(details.PartCount, Is.EqualTo(7));
            Assert.That(details.Build!.HasModel, Is.True);
            Assert.That(details.Build.Steps.Select(s => s.Title), Is.EqualTo(new[] { "Base", "Strato 1", "Strato 4" }));
            Assert.That(details.Build.Parts.Select(p => (p.PartNumber, p.ColorName, p.Quantity)), Is.EqualTo(new[]
            {
                ("3001", "Red", 4),
                ("3003", "White", 2),
                ("3020", "Black", 1)
            }));
            Assert.That(details.Build.Parts[0].ColorRgb, Is.EqualTo("C91A09"));
            Assert.That(details.Build.Dimensions, Does.StartWith("4 x 2 bottoncini"));
            Assert.That(details.Build.Availability, Is.Null);
            Assert.That(details.Build.Parts[0].OwnedQuantity, Is.Null);
            Assert.That(details.Messages[^1].Content, Does.Contain("3 passi e 7 pezzi"));
            Assert.That(details.CoverColorRgb, Is.EqualTo("C91A09"));
            Assert.That(Designer.Requests.Single().CurrentDraft, Is.EqualTo(FakeBuildDesigner.Draft).UsingPropertiesComparer());
            Assert.That(request.Scene, Is.SameAs(FakeBuildDesigner.Model.Scene));
            Assert.That(request.Mode, Is.EqualTo(BuildEngineModes.Strict));
            Assert.That(request.Inventory, Is.Null, "senza vincolo il motore può usare qualunque pezzo");
        });

        await using var context = Database.CreateContext();
        var saved = DesignJson.Deserialize<BuildPlan>((await context.PlaygroundProjects.FindAsync(project.Id))!.BuildJson);
        Assert.Multiple(() =>
        {
            Assert.That(saved!.Placements, Has.Count.EqualTo(7));
            Assert.That(saved.LDraw, Does.Contain("3020.dat"));
        });
    }

    [Test]
    public async Task UnbuildableScene_IsSentBackToTheDesignerWithTheProblems()
    {
        var project = await AddProjectAsync(WithDraft);
        Engine.Builds.Enqueue(FakeBuildEngine.Invalid("4 cells at x 20-21 are not attached."));
        var corrected = FakeBuildDesigner.Model with { Description = "Corretto." };
        Designer.Builds.Enqueue(FakeBuildDesigner.Model);
        Designer.Builds.Enqueue(corrected);

        var result = await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(Designer.Requests, Has.Count.EqualTo(2));
            Assert.That(Designer.Requests[0].Feedback, Is.Null);
            Assert.That(Designer.Requests[1].Feedback, Does.Contain("4 cells at x 20-21 are not attached."));
            Assert.That(Designer.Requests[1].Feedback, Does.Contain("\"type\":\"box\""), "la scena precedente è allegata");
            Assert.That(Engine.Requests.Select(r => r.Mode), Is.EqualTo(new[] { BuildEngineModes.Strict, BuildEngineModes.Strict }));
            Assert.That(result.Value.Build!.Description, Is.EqualTo("Corretto."));
        });
    }

    private static readonly DesignDraft DraftWithSheet = FakeBuildDesigner.Draft with
    {
        Elements = [new DesignElement("torre", "Torre a strisce", "Red"), new DesignElement("luce", "Luce in cima", "Yellow")]
    };

    private static readonly DesignedModel MatchingModel = FakeBuildDesigner.Model with
    {
        Scene = new BuildScene([], Components:
        [
            new SceneComponent("cylinder", "torre", "Red", Radius: 3, Height: 8),
            new SceneComponent("cylinder", "luce", "Yellow", Radius: 1, Height: 1, Attach: new ComponentAttach("torre"))
        ])
    };

    private static void WithDesignSheet(BrickMind.Data.Playground.PlaygroundProject project) =>
        project.SetDraft(DesignJson.Serialize(DraftWithSheet), "Faro", 120, "C91A09", Start);

    [Test]
    public async Task SceneMissingDraftElements_IsSentBackBeforeTheEngine()
    {
        var project = await AddProjectAsync(WithDesignSheet);
        Designer.Builds.Enqueue(FakeBuildDesigner.Model);
        Designer.Builds.Enqueue(MatchingModel);

        var result = await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(Designer.Requests[1].Feedback, Does.Contain("does not match the approved draft")
                .And.Contain("\"torre\"").And.Contain("\"luce\""));
            Assert.That(Engine.Requests.Single().Scene, Is.SameAs(MatchingModel.Scene), "solo la scena corretta va al motore");
        });
    }

    [Test]
    public async Task OnTheLastAttempt_ADifferentSceneIsBuiltAnyway()
    {
        var project = await AddProjectAsync(WithDesignSheet);

        var result = await HandleAsync(project.Id, maxAttempts: 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(Designer.Requests, Has.Count.EqualTo(1));
            Assert.That(Engine.Requests, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task StillUnbuildableAfterAllAttempts_TheEngineRepairsTheLastScene()
    {
        var project = await AddProjectAsync(WithDraft);
        Engine.Builds.Enqueue(FakeBuildEngine.Invalid("first"));
        Engine.Builds.Enqueue(FakeBuildEngine.Invalid("second"));
        Engine.Builds.Enqueue(FakeBuildEngine.Valid with
        {
            Warnings = [new EngineProblem("floating_removed", "removed", new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["count"] = System.Text.Json.JsonSerializer.SerializeToElement(4)
            })]
        });

        var result = await HandleAsync(project.Id, maxAttempts: 2);

        Assert.Multiple(() =>
        {
            Assert.That(Designer.Requests, Has.Count.EqualTo(2));
            Assert.That(Engine.Requests.Select(r => r.Mode),
                Is.EqualTo(new[] { BuildEngineModes.Strict, BuildEngineModes.Strict, BuildEngineModes.Repair }));
            Assert.That(result.Value.Build!.Warnings.Single(), Does.Contain("eliminate 4 parti"));
        });
    }

    [Test]
    public async Task NothingBuildableEvenAfterRepair_IsAnErrorAndLeavesTheDraft()
    {
        var project = await AddProjectAsync(WithDraft);
        Engine.Builds.Enqueue(FakeBuildEngine.Invalid("a"));
        Engine.Builds.Enqueue(FakeBuildEngine.Invalid("b"));

        var result = await HandleAsync(project.Id, maxAttempts: 1);

        await using var context = Database.CreateContext();
        Assert.Multiple(async () =>
        {
            Assert.That(result.Error, Is.EqualTo(BuildEngineErrors.Unbuildable));
            Assert.That((await context.PlaygroundProjects.FindAsync(project.Id))!.IsCompleted, Is.False);
        });
    }

    [Test]
    public async Task InvalidDesignerResponseAfterAScene_RepairsTheSceneAlreadyReceived()
    {
        var project = await AddProjectAsync(WithDraft);
        Engine.Builds.Enqueue(FakeBuildEngine.Invalid("a"));
        Designer.Builds.Enqueue(FakeBuildDesigner.Model);
        Designer.Builds.Enqueue(DesignerErrors.InvalidResponse);

        var result = await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(Engine.Requests[^1].Mode, Is.EqualTo(BuildEngineModes.Repair));
            Assert.That(Engine.Requests[^1].Scene, Is.SameAs(FakeBuildDesigner.Model.Scene));
        });
    }

    [Test]
    public async Task EngineUnavailable_IsReturned()
    {
        var project = await AddProjectAsync(WithDraft);
        Engine.Builds.Enqueue(BuildEngineErrors.Unavailable);

        var result = await HandleAsync(project.Id);

        Assert.That(result.Error, Is.EqualTo(BuildEngineErrors.Unavailable));
    }

    [Test]
    public async Task HighlightMissingParts_ComparesWithCollection()
    {
        await AddOwnedSetAsync("1-1", 1,
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 3, false, "https://img/3001.jpg"),
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 1, true, null));
        var project = await AddProjectAsync(WithDraft, highlightMissingParts: true);

        var result = await HandleAsync(project.Id);

        var build = result.Value.Build!;
        Assert.Multiple(() =>
        {
            // 3 pezzi più 1 ricambio: i ricambi contano come pezzi posseduti.
            Assert.That(build.Parts[0].OwnedQuantity, Is.EqualTo(4));
            Assert.That(build.Parts[0].MissingQuantity, Is.Zero);
            Assert.That(build.Parts[0].ImageUrl, Is.EqualTo("https://img/3001.jpg"));
            Assert.That(build.Parts[1].OwnedQuantity, Is.Zero);
            Assert.That(build.Parts[1].MissingQuantity, Is.EqualTo(2));
            Assert.That(build.Availability, Is.EqualTo(new PartAvailabilitySummary(7, 3, 2)));
            Assert.That(build.Steps[1].Parts[0].OwnedQuantity, Is.Null, "il confronto è solo sulla distinta");
            Assert.That(Designer.Requests.Single().AvailableParts, Is.Null, "nessun vincolo per il progettista");
            Assert.That(Engine.Requests.Single().Inventory, Is.Null, "nessun vincolo per il motore");
        });
    }

    [Test]
    public async Task UseOwnedPartsOnly_PassesTheCollectionToDesignerAndEngine()
    {
        await AddOwnedSetAsync("1-1", 2,
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 2, false, null),
            CatalogSetPart.Create("3020", "Plate 2 x 4", "Black", "05131D", 1, false, null));
        var project = await AddProjectAsync(WithDraft, useOwnedPartsOnly: true);

        await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(Designer.Requests.Single().AvailableParts!.Select(p => (p.PartNumber, p.Quantity)),
                Is.EquivalentTo(new[] { ("3001", 4L), ("3020", 2L) }));
            Assert.That(Engine.Requests.Single().Inventory, Is.EquivalentTo(new[]
            {
                new EngineInventoryItem("3001", "Red", 4),
                new EngineInventoryItem("3020", "Black", 2)
            }));
        });
    }

    [Test]
    public async Task TheDesignerStartsFromTheSketchShownAsPreview()
    {
        var project = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.SetPreview(DesignJson.Serialize(FakeBuildDesigner.Sketch), Start);
        });

        await HandleAsync(project.Id);

        Assert.That(Designer.Requests.Single().Sketch, Is.EqualTo(FakeBuildDesigner.Sketch).UsingPropertiesComparer());
    }

    [Test]
    public async Task Ideation_RequiresDraft()
    {
        var project = await AddProjectAsync();

        var result = await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.DraftRequired));
            Assert.That(Designer.Requests, Is.Empty);
            Assert.That(Engine.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task CompletedProject_CanBeRegenerated()
    {
        var project = await AddProjectAsync(Completed);
        var messages = project.Messages.Count;

        var result = await HandleAsync(project.Id);

        var details = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(details.Status, Is.EqualTo(ProjectStatuses.Completed));
            Assert.That(details.Job, Is.Null, "rigenerazione conclusa");
            Assert.That(details.Build!.HasModel, Is.True);
            Assert.That(details.Messages, Has.Count.EqualTo(messages), "la conversazione chiusa non cambia");
            Assert.That(Designer.Requests.Single().CurrentDraft, Is.EqualTo(FakeBuildDesigner.Draft).UsingPropertiesComparer());
        });
    }

    [Test]
    public async Task CompletedProject_FailedRegeneration_KeepsThePreviousBuildAndCanBeRetried()
    {
        var project = await AddProjectAsync(Completed);
        Designer.Builds.Enqueue(DesignerErrors.TimedOut);

        var result = await HandleAsync(project.Id, maxAttempts: 1);

        await using var context = Database.CreateContext();
        var saved = (await context.PlaygroundProjects.FindAsync(project.Id))!;
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(DesignerErrors.TimedOut));
            Assert.That(saved.IsCompleted, Is.True);
            Assert.That(saved.BuildJson, Is.Not.Null, "il progetto precedente resta disponibile");
            Assert.That(saved.JobState, Is.EqualTo(PlaygroundJobState.Failed));
        });

        var retried = await new RetryPlaygroundJob.Handler(context, Queue, Inventory(context), Clock, JobOptions)
            .HandleAsync(UserId, project.Id, CancellationToken.None);
        Assert.That(retried.Value.Job!.State, Is.EqualTo("queued"));
    }

    [Test]
    public void CompletedProject_AcceptsOnlyBuildJobs()
    {
        var project = PlaygroundProject.Create(UserId, "Faro", false, false, Start);
        Completed(project);

        Assert.Multiple(() =>
        {
            Assert.That(() => project.RequestJob(PlaygroundJobKind.Draft, Start), Throws.InvalidOperationException);
            Assert.That(() => project.RequestJob(PlaygroundJobKind.Reply, Start), Throws.InvalidOperationException);
            Assert.That(() => project.RequestJob(PlaygroundJobKind.Build, Start), Throws.Nothing);
        });
    }

    [Test]
    public async Task Request_QueuesTheBuildAndAnswersImmediately()
    {
        var project = await AddProjectAsync(WithDraft);
        Clock.Advance(TimeSpan.FromMinutes(1));

        await using var context = Database.CreateContext();
        var handler = new GeneratePlaygroundBuild.Handler(context, Queue, Inventory(context), Clock, JobOptions);
        var first = await handler.HandleAsync(UserId, project.Id, CancellationToken.None);
        var second = await handler.HandleAsync(UserId, project.Id, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(first.Value.Job, Is.EqualTo(new PlaygroundJobDetails(PlaygroundJobs.Build, PlaygroundJobs.Queued, null, Start.AddMinutes(1), 0)));
            Assert.That(first.Value.Status, Is.EqualTo(ProjectStatuses.Draft));
            Assert.That(first.Value.CanSendMessages, Is.False, "la bozza non cambia durante la generazione");
            Assert.That(second.Value.Job!.State, Is.EqualTo(PlaygroundJobs.Queued));
            Assert.That(Queued(PlaygroundJobLane.Build), Is.EqualTo(new[] { project.Id }), "una seconda richiesta non avvia un'altra generazione");
            Assert.That(Queued(PlaygroundJobLane.Conversation), Is.Empty);
            Assert.That(Designer.Requests, Is.Empty, "la generazione avviene in background");
        });
    }

    [Test]
    public async Task Failure_IsSavedOnTheProjectAndCanBeRetried()
    {
        var project = await AddProjectAsync(WithDraft);
        Engine.Builds.Enqueue(BuildEngineErrors.Unavailable);

        await HandleAsync(project.Id);
        var failed = await DetailsAsync(project.Id);
        Assert.Multiple(() =>
        {
            Assert.That(failed.Job!.Kind, Is.EqualTo(PlaygroundJobs.Build));
            Assert.That(failed.Job.State, Is.EqualTo(PlaygroundJobs.Failed));
            Assert.That(failed.Job.Error, Is.EqualTo(BuildEngineErrors.Unavailable.Description));
            Assert.That(failed.CanSendMessages, Is.True, "dopo un errore la bozza si può di nuovo modificare");
        });

        var retried = await HandleAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(retried.Value.Status, Is.EqualTo(ProjectStatuses.Completed));
            Assert.That(retried.Value.Job, Is.Null);
        });
    }

    [Test]
    public async Task UnexpectedErrors_FailTheBuildWithAGenericMessage()
    {
        var project = await AddProjectAsync(WithDraft);
        Designer.BuildException = new InvalidOperationException("boom");

        var result = await HandleAsync(project.Id);

        await using var context = Database.CreateContext();
        var saved = (await context.PlaygroundProjects.FindAsync(project.Id))!;
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Description, Is.EqualTo(RunPlaygroundJob.UnexpectedError));
            Assert.That(saved.JobState, Is.EqualTo(PlaygroundJobState.Failed));
            Assert.That(saved.JobError, Is.EqualTo(RunPlaygroundJob.UnexpectedError));
        });
    }

    [Test]
    public async Task Run_WithoutAPendingRequest_DoesNothing()
    {
        var project = await AddProjectAsync(WithDraft);

        await using var context = Database.CreateContext();
        var result = await Runner(context).HandleAsync(project.Id, CancellationToken.None);
        var missing = await Runner(context).HandleAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess && missing.IsSuccess, Is.True);
            Assert.That(Designer.Requests, Is.Empty);
        });
    }

    [Test]
    public async Task Workers_OnStartup_RequeueInterruptedJobsInTheirLane()
    {
        var running = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start);
            p.StartJob(Start);
        });
        var queued = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start.AddMinutes(1));
        });
        var reply = await AddProjectAsync(p => p.RequestJob(PlaygroundJobKind.Reply, Start));
        await AddProjectAsync(WithDraft);
        var scopes = new ServiceCollection()
            .AddScoped(_ => Database.CreateContext())
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        await new RunPlaygroundJob.BuildWorker(Queue, scopes, NullLogger<RunPlaygroundJob.BuildWorker>.Instance)
            .RecoverAsync(CancellationToken.None);
        var builds = Queued(PlaygroundJobLane.Build);
        var conversations = Queued(PlaygroundJobLane.Conversation);
        await new RunPlaygroundJob.ConversationWorker(Queue, scopes, NullLogger<RunPlaygroundJob.ConversationWorker>.Instance)
            .RecoverAsync(CancellationToken.None);

        await using var context = Database.CreateContext();
        Assert.Multiple(async () =>
        {
            Assert.That(builds, Is.EqualTo(new[] { running.Id, queued.Id }));
            Assert.That(conversations, Is.Empty, "ogni servizio riprende solo i lavori della sua corsia");
            Assert.That(Queued(PlaygroundJobLane.Conversation), Is.EqualTo(new[] { reply.Id }));
            Assert.That((await context.PlaygroundProjects.FindAsync(running.Id))!.JobState, Is.EqualTo(PlaygroundJobState.Queued));
        });
    }

    [Test]
    public async Task DesignerFailure_LeavesDraft()
    {
        var project = await AddProjectAsync(WithDraft);
        Designer.Builds.Enqueue(DesignerErrors.InvalidResponse);

        var result = await HandleAsync(project.Id);

        await using var context = Database.CreateContext();
        var saved = await context.PlaygroundProjects.FindAsync(project.Id);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(DesignerErrors.InvalidResponse));
            Assert.That(saved!.IsCompleted, Is.False);
            Assert.That(saved.BuildJson, Is.Null);
            Assert.That(saved.JobState, Is.EqualTo(PlaygroundJobState.Failed));
            Assert.That(saved.JobError, Is.EqualTo(DesignerErrors.InvalidResponse.Description));
            Assert.That(Engine.Requests, Is.Empty);
        });
    }
}
