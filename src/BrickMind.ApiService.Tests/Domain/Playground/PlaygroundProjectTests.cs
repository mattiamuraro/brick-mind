using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Tests.Domain.Playground;

public class PlaygroundProjectTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Later = Now.AddMinutes(10);
    private static readonly Guid UserId = Guid.NewGuid();

    private static PlaygroundProject NewProject(bool useOwnedPartsOnly = false) =>
        PlaygroundProject.Create(UserId, "  Faro  ", useOwnedPartsOnly, highlightMissingParts: true, Now);

    [Test]
    public void Create_StartsInIdeation()
    {
        var project = NewProject();

        Assert.Multiple(() =>
        {
            Assert.That(project.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(project.UserId, Is.EqualTo(UserId));
            Assert.That(project.Title, Is.EqualTo("Faro"));
            Assert.That(project.Status, Is.EqualTo(PlaygroundProjectStatus.Ideation));
            Assert.That(project.HighlightMissingParts, Is.True);
            Assert.That(project.IsReadyForDraft, Is.False);
            Assert.That(project.DraftVersion, Is.Zero);
            Assert.That(project.Messages, Is.Empty);
            Assert.That(project.CreatedAtUtc, Is.EqualTo(Now));
            Assert.That(project.UpdatedAtUtc, Is.EqualTo(Now));
        });
    }

    [Test]
    public void SetBrief_SavesTheBriefUntilTheProjectIsCompleted()
    {
        var project = NewProject();

        project.SetBrief("{\"subject\":\"Faro\"}", Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.BriefJson, Is.EqualTo("{\"subject\":\"Faro\"}"));
            Assert.That(project.UpdatedAtUtc, Is.EqualTo(Later));
            Assert.That(() => project.SetBrief(" ", Later), Throws.ArgumentException);
        });

        project.SetDraft("{}", "Faro", 10, null, Later);
        project.Complete("{}", "Faro", 10, null, Later);
        Assert.That(() => project.SetBrief("{}", Later), Throws.InvalidOperationException);
    }

    [Test]
    public void Rename_TrimsAndTruncates()
    {
        var project = NewProject();

        project.Rename(new string('a', PlaygroundProject.TitleMaxLength + 10), Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.Title, Has.Length.EqualTo(PlaygroundProject.TitleMaxLength));
            Assert.That(project.UpdatedAtUtc, Is.EqualTo(Later));
        });
    }

    [Test]
    public void AddMessage_NumbersMessagesInOrderAndTrimsContent()
    {
        var project = NewProject();

        var first = project.AddMessage(PlaygroundMessageRole.User, "  Ciao  ", Now);
        var second = project.AddMessage(PlaygroundMessageRole.Assistant, "Ciao!", Later);

        Assert.Multiple(() =>
        {
            Assert.That(first.Sequence, Is.EqualTo(1));
            Assert.That(second.Sequence, Is.EqualTo(2));
            Assert.That(first.Content, Is.EqualTo("Ciao"));
            Assert.That(first.ProjectId, Is.EqualTo(project.Id));
            Assert.That(project.UpdatedAtUtc, Is.EqualTo(Later));
        });
    }

    [Test]
    public void AddMessage_TruncatesVeryLongContent()
    {
        var message = NewProject().AddMessage(
            PlaygroundMessageRole.Assistant, new string('x', PlaygroundMessage.ContentMaxLength + 1), Now);

        Assert.That(message.Content, Has.Length.EqualTo(PlaygroundMessage.ContentMaxLength));
    }

    [Test]
    public void AddMessage_BeyondLimit_Throws()
    {
        var project = NewProject();
        for (var i = 0; i < PlaygroundProject.MaxMessages; i++)
        {
            project.AddMessage(PlaygroundMessageRole.User, "x", Now);
        }

        Assert.Multiple(() =>
        {
            Assert.That(project.CanAddMessages, Is.False);
            Assert.That(() => project.AddMessage(PlaygroundMessageRole.User, "x", Now), Throws.InvalidOperationException);
        });
    }

    [Test]
    public void ApplyReply_RenamesOnlyBeforeFirstDraft()
    {
        var project = NewProject();

        project.ApplyReply(isReadyForDraft: true, "Faro sulla scogliera", Later);
        var titleBeforeDraft = project.Title;
        project.SetDraft("{}", "Faro definitivo", 100, null, Later);
        project.ApplyReply(isReadyForDraft: true, "Altro titolo", Later);

        Assert.Multiple(() =>
        {
            Assert.That(titleBeforeDraft, Is.EqualTo("Faro sulla scogliera"));
            Assert.That(project.Title, Is.EqualTo("Faro definitivo"));
            Assert.That(project.IsReadyForDraft, Is.True);
        });
    }

    [Test]
    public void ApplyReply_BlankTitle_KeepsCurrent()
    {
        var project = NewProject();

        project.ApplyReply(isReadyForDraft: false, " ", Later);

        Assert.That(project.Title, Is.EqualTo("Faro"));
    }

    [Test]
    public void SetDraft_IncrementsVersionAndNormalizesCover()
    {
        var project = NewProject();

        project.SetDraft("{\"v\":1}", "Faro", 100, "#c91a09", Now);
        project.SetDraft("{\"v\":2}", "Faro", 150, "nope", Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.Status, Is.EqualTo(PlaygroundProjectStatus.Draft));
            Assert.That(project.DraftVersion, Is.EqualTo(2));
            Assert.That(project.DraftJson, Is.EqualTo("{\"v\":2}"));
            Assert.That(project.PartCount, Is.EqualTo(150));
            Assert.That(project.CoverColorRgb, Is.Null, "colore non valido");
            Assert.That(project.UpdatedAtUtc, Is.EqualTo(Later));
        });
    }

    [Test]
    public void Complete_RequiresDraft()
    {
        var project = NewProject();

        Assert.That(() => project.Complete("{}", "Faro", 10, null, Now), Throws.InvalidOperationException);
    }

    [Test]
    public void Complete_FreezesProject()
    {
        var project = NewProject();
        project.SetDraft("{}", "Faro", 100, "C91A09", Now);

        project.Complete("{\"steps\":[]}", "Faro finito", 42, null, Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.Status, Is.EqualTo(PlaygroundProjectStatus.Completed));
            Assert.That(project.IsCompleted, Is.True);
            Assert.That(project.CanAddMessages, Is.False);
            Assert.That(project.Title, Is.EqualTo("Faro finito"));
            Assert.That(project.PartCount, Is.EqualTo(42));
            Assert.That(project.BuildVersion, Is.EqualTo(1));
            Assert.That(project.CoverColorRgb, Is.EqualTo("C91A09"), "resta il colore della bozza");
            Assert.That(() => project.AddMessage(PlaygroundMessageRole.User, "x", Later), Throws.InvalidOperationException);
            Assert.That(() => project.SetDraft("{}", "x", 1, null, Later), Throws.InvalidOperationException);
            Assert.That(() => project.ApplyReply(true, null, Later), Throws.InvalidOperationException);
        });
    }

    [Test]
    public void Complete_Regeneration_IncrementsTheBuildVersion()
    {
        var project = NewProject();
        project.SetDraft("{}", "Faro", 100, "C91A09", Now);
        Assert.That(project.BuildVersion, Is.Zero);

        project.Complete("{\"steps\":[]}", "Faro", 42, null, Later);
        project.Complete("{\"steps\":[]}", "Faro", 40, null, Later);

        Assert.That(project.BuildVersion, Is.EqualTo(2));
    }

    [Test]
    public void UpdateOptions_OnCompletedProject_OnlyHighlightCanChange()
    {
        var project = NewProject(useOwnedPartsOnly: true);
        project.SetDraft("{}", "Faro", 100, null, Now);
        project.Complete("{}", "Faro", 10, null, Now);

        project.UpdateOptions(useOwnedPartsOnly: true, highlightMissingParts: false, Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.HighlightMissingParts, Is.False);
            Assert.That(() => project.UpdateOptions(false, false, Later), Throws.InvalidOperationException);
        });
    }

    [Test]
    public void SetPreview_StoresTheSketchAndIncrementsTheVersion()
    {
        var project = NewProject();

        project.SetPreview("{\"shapes\":[1]}", Now);
        project.SetPreview("{\"shapes\":[2]}", Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.PreviewSceneJson, Is.EqualTo("{\"shapes\":[2]}"));
            Assert.That(project.PreviewVersion, Is.EqualTo(2));
            Assert.That(project.UpdatedAtUtc, Is.EqualTo(Later));
        });
    }

    [Test]
    public void SetPreview_OnCompletedProject_IsRejected()
    {
        var project = NewProject();
        project.SetDraft("{}", "Faro", 10, null, Now);
        project.Complete("{}", "Faro", 10, null, Now);

        Assert.That(() => project.SetPreview("{}", Later), Throws.InvalidOperationException);
    }

    [Test]
    public void BuildLifecycle_QueuedRunningCompleted()
    {
        var project = NewProject();
        project.SetDraft("{}", "Faro", 10, null, Now);

        project.RequestJob(PlaygroundJobKind.Build, Later);
        Assert.Multiple(() =>
        {
            Assert.That(project.JobKind, Is.EqualTo(PlaygroundJobKind.Build));
            Assert.That(project.JobState, Is.EqualTo(PlaygroundJobState.Queued));
            Assert.That(project.IsBuilding, Is.True);
            Assert.That(project.JobRequestedAtUtc, Is.EqualTo(Later));
            Assert.That(project.CanAddMessages, Is.False);
            Assert.That(() => project.SetDraft("{}", "Faro", 10, null, Later), Throws.InvalidOperationException);
            Assert.That(() => project.RequestJob(PlaygroundJobKind.Build, Later), Throws.InvalidOperationException);
            Assert.That(() => project.RequestJob(PlaygroundJobKind.Reply, Later), Throws.InvalidOperationException, "un lavoro alla volta");
            Assert.That(() => project.UpdateOptions(true, true, Later), Throws.InvalidOperationException);
        });

        project.StartJob(Later);
        Assert.That(project.JobState, Is.EqualTo(PlaygroundJobState.Running));

        project.Complete("{}", "Faro", 10, null, Later);
        Assert.Multiple(() =>
        {
            Assert.That(project.JobState, Is.EqualTo(PlaygroundJobState.None));
            Assert.That(project.JobKind, Is.EqualTo(PlaygroundJobKind.None));
            Assert.That(project.IsCompleted, Is.True);
        });
    }

    [Test]
    public void ReplyJob_BlocksTheConversationUntilFinished()
    {
        var project = NewProject();

        project.RequestJob(PlaygroundJobKind.Reply, Now);
        Assert.Multiple(() =>
        {
            Assert.That(project.IsBusy, Is.True);
            Assert.That(project.IsBuilding, Is.False);
            Assert.That(project.CanAddMessages, Is.False);
        });

        project.StartJob(Now);
        project.SetDraft("{}", "Faro", 10, null, Later);
        project.FinishJob(Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.IsBusy, Is.False);
            Assert.That(project.JobKind, Is.EqualTo(PlaygroundJobKind.None));
            Assert.That(project.CanAddMessages, Is.True);
        });
    }

    [Test]
    public void FailJob_StoresTheReasonAndAllowsARetry()
    {
        var project = NewProject();
        project.SetDraft("{}", "Faro", 10, null, Now);
        project.RequestJob(PlaygroundJobKind.Build, Now);
        project.StartJob(Now);

        project.FailJob(new string('x', PlaygroundProject.JobErrorMaxLength + 10), Later);

        Assert.Multiple(() =>
        {
            Assert.That(project.JobState, Is.EqualTo(PlaygroundJobState.Failed));
            Assert.That(project.JobError, Has.Length.EqualTo(PlaygroundProject.JobErrorMaxLength));
            Assert.That(project.IsBuilding, Is.False);
            Assert.That(project.CanAddMessages, Is.True);
        });

        project.RetryJob(Later);
        Assert.Multiple(() =>
        {
            Assert.That(project.JobError, Is.Null);
            Assert.That(project.JobKind, Is.EqualTo(PlaygroundJobKind.Build), "si riprova lo stesso lavoro");
            Assert.That(project.JobState, Is.EqualTo(PlaygroundJobState.Queued));
        });
    }

    [TestCase(PlaygroundJobState.Queued)]
    [TestCase(PlaygroundJobState.Running)]
    [TestCase(PlaygroundJobState.Failed)]
    public void CancelJob_ClearsTheJobInAnyState(PlaygroundJobState state)
    {
        var project = NewProject();
        project.RequestJob(PlaygroundJobKind.Draft, Now);
        if (state != PlaygroundJobState.Queued)
        {
            project.StartJob(Now);
        }

        if (state == PlaygroundJobState.Failed)
        {
            project.FailJob("errore", Now);
        }

        var cancelled = project.CancelJob(Later);

        Assert.Multiple(() =>
        {
            Assert.That(cancelled, Is.EqualTo(PlaygroundJobKind.Draft));
            Assert.That(project.JobState, Is.EqualTo(PlaygroundJobState.None));
            Assert.That(project.JobError, Is.Null);
            Assert.That(project.CanAddMessages, Is.True);
            Assert.That(() => project.CancelJob(Later), Throws.InvalidOperationException, "niente da annullare");
        });
    }

    [Test]
    public void JobTransitions_RequireTheRightState()
    {
        var project = NewProject();

        Assert.Multiple(() =>
        {
            Assert.That(() => project.RequestJob(PlaygroundJobKind.Build, Now), Throws.InvalidOperationException, "serve una bozza");
            Assert.That(() => project.RequestJob(PlaygroundJobKind.None, Now), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => project.StartJob(Now), Throws.InvalidOperationException);
            Assert.That(() => project.FailJob("x", Now), Throws.InvalidOperationException);
            Assert.That(() => project.FinishJob(Now), Throws.InvalidOperationException);
            Assert.That(() => project.RetryJob(Now), Throws.InvalidOperationException);
        });
    }

    [Test]
    public void RequeueJob_PutsAnInterruptedJobBackInTheQueue()
    {
        var project = NewProject();
        project.SetDraft("{}", "Faro", 10, null, Now);
        project.RequestJob(PlaygroundJobKind.Build, Now);
        project.StartJob(Now);

        project.RequeueJob();

        Assert.That(project.JobState, Is.EqualTo(PlaygroundJobState.Queued));
    }
}
