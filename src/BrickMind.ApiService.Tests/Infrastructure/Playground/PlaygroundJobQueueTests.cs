using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground;

/// <summary>
/// Segnali della coda: chi segue i lavori di un utente si risveglia solo per i suoi cambiamenti
/// o, se ha lavori in coda, quando la coda avanza.
/// </summary>
public class PlaygroundJobQueueTests
{
    private readonly Guid _mario = Guid.NewGuid();
    private readonly Guid _luigi = Guid.NewGuid();

    [Test]
    public void OtherUsersChanges_DoNotWakeTheUser()
    {
        var queue = new PlaygroundJobQueue();
        var mine = queue.NextChangeFor(_mario);

        queue.Enqueue(Guid.NewGuid(), _luigi, PlaygroundJobKind.Reply);
        queue.NotifyChanged(_luigi);

        Assert.That(mine.IsCompleted, Is.False);
    }

    [Test]
    public void OwnChange_WakesTheUser_NotTheQueueWatchers()
    {
        var queue = new PlaygroundJobQueue();
        var mine = queue.NextChangeFor(_mario);
        var progress = queue.NextQueueProgress;

        queue.Enqueue(Guid.NewGuid(), _mario, PlaygroundJobKind.Reply);

        Assert.Multiple(() =>
        {
            Assert.That(mine.IsCompleted, Is.True);
            Assert.That(progress.IsCompleted, Is.False, "un lavoro in più in fondo alla coda non sposta gli altri");
            Assert.That(queue.NextChangeFor(_mario).IsCompleted, Is.False, "il segnale successivo è nuovo");
        });
    }

    [Test]
    public void FinishedOrCancelledJob_AdvancesTheQueue()
    {
        var queue = new PlaygroundJobQueue();
        var mine = queue.NextChangeFor(_mario);
        var progress = queue.NextQueueProgress;

        queue.NotifyChanged(_luigi, queueAdvanced: true);
        var afterFinish = progress.IsCompleted;
        progress = queue.NextQueueProgress;
        queue.Cancel(Guid.NewGuid(), _luigi);

        Assert.Multiple(() =>
        {
            Assert.That(afterFinish, Is.True);
            Assert.That(progress.IsCompleted, Is.True);
            Assert.That(mine.IsCompleted, Is.False);
        });
    }

    [Test]
    public void ReleasingALane_AdvancesTheQueue()
    {
        var queue = new PlaygroundJobQueue();
        var job = queue.Start(Guid.NewGuid(), CancellationToken.None);
        var progress = queue.NextQueueProgress;
        var mine = queue.NextChangeFor(_mario);

        job.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(progress.IsCompleted, Is.True);
            Assert.That(mine.IsCompleted, Is.False);
        });
    }

    [Test]
    public void NotifyAll_WakesEveryone()
    {
        var queue = new PlaygroundJobQueue();
        var mario = queue.NextChangeFor(_mario);
        var luigi = queue.NextChangeFor(_luigi);

        queue.NotifyChanged();

        Assert.That(new[] { mario.IsCompleted, luigi.IsCompleted, queue.NextChange.IsCompleted }, Is.EqualTo(new[] { true, true, false }));
    }
}
