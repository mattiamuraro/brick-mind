namespace BrickMind.IntegrationTests.Database;

public class MigrationServiceTests
{
    [Test]
    public async Task MigrationService_OnEmptyDatabase_CompletesWithExitCodeZero()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        var resourceEvent = await AspireAppFixture.App.ResourceNotifications.WaitForResourceAsync(
            "migrations",
            e => KnownResourceStates.TerminalStates.Contains(e.Snapshot.State?.Text),
            cts.Token);

        Assert.Multiple(() =>
        {
            Assert.That(resourceEvent.Snapshot.State?.Text, Is.EqualTo(KnownResourceStates.Finished));
            Assert.That(resourceEvent.Snapshot.ExitCode, Is.EqualTo(0));
        });
    }
}
