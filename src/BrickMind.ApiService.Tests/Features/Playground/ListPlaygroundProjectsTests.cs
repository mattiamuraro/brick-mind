using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Tests.Features.Playground;

public class ListPlaygroundProjectsTests : PlaygroundTestContext
{
    private async Task<Result<ListPlaygroundProjects.Response>> HandleAsync(ListPlaygroundProjects.Filter filter)
    {
        await using var context = Database.CreateContext();
        return await new ListPlaygroundProjects.Handler(context, new ListPlaygroundProjects.Validator())
            .HandleAsync(UserId, filter, CancellationToken.None);
    }

    [SetUp]
    public async Task SeedAsync()
    {
        // L'ordine di inserimento coincide con UpdatedAtUtc crescente (impostato da Rename/SetDraft/Complete).
        await AddProjectAsync(title: "Castello");
        await AddProjectAsync(WithDraft, title: "Astronave");
        await AddProjectAsync(Completed, title: "Bus");
        var other = await AddUserAsync("luigi");
        await AddProjectAsync(userId: other.Id, title: "Castello di Luigi");
    }

    [Test]
    public async Task Default_ReturnsOwnProjectsMostRecentlyUpdatedFirst()
    {
        var result = await HandleAsync(new ListPlaygroundProjects.Filter());

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.TotalCount, Is.EqualTo(3));
            Assert.That(result.Value.Page, Is.EqualTo(1));
            Assert.That(result.Value.PageSize, Is.EqualTo(ListPlaygroundProjects.DefaultPageSize));
            Assert.That(result.Value.Items.Select(i => i.Status), Is.EquivalentTo(new[] { "ideation", "draft", "completed" }));
            Assert.That(result.Value.Items.All(i => i.Title != "Castello di Luigi"), Is.True);
        });
    }

    [Test]
    public async Task FiltersByStatus()
    {
        var result = await HandleAsync(new ListPlaygroundProjects.Filter(Status: "completed"));

        var item = result.Value.Items.Single();
        Assert.Multiple(() =>
        {
            Assert.That(item.Title, Is.EqualTo("Faro"));
            Assert.That(item.PartCount, Is.EqualTo(7));
            Assert.That(item.DraftVersion, Is.EqualTo(1));
            Assert.That(item.BuildVersion, Is.EqualTo(1));
            Assert.That(item.CoverColorRgb, Is.EqualTo("C91A09"));
        });
    }

    [Test]
    public async Task FiltersByBackgroundJob()
    {
        await AddProjectAsync(p => p.RequestJob(BrickMind.Data.Playground.PlaygroundJobKind.Reply, Start), title: "Treno");
        await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(BrickMind.Data.Playground.PlaygroundJobKind.Build, Start);
            p.StartJob(Start);
            p.FailJob("Il motore non risponde.", Start);
        }, title: "Nave");

        var working = await HandleAsync(new ListPlaygroundProjects.Filter(Status: ListPlaygroundProjects.WorkingStatus));
        var failed = await HandleAsync(new ListPlaygroundProjects.Filter(Status: ListPlaygroundProjects.FailedStatus));

        Assert.Multiple(() =>
        {
            Assert.That(working.Value.Items.Single().Title, Is.EqualTo("Treno"));
            Assert.That(working.Value.Items.Single().Job, Is.EqualTo(new ListPlaygroundProjects.JobSummary("reply", "queued")));
            Assert.That(failed.Value.Items.Single().Job, Is.EqualTo(new ListPlaygroundProjects.JobSummary("build", "failed")));
        });
    }

    [Test]
    public async Task FiltersByTitle()
    {
        var result = await HandleAsync(new ListPlaygroundProjects.Filter(Title: " Cast "));

        Assert.That(result.Value.Items.Single().Title, Is.EqualTo("Castello"));
    }

    [Test]
    public async Task SortsAndPaginates()
    {
        var byTitle = await HandleAsync(new ListPlaygroundProjects.Filter(Sort: "title"));
        var byParts = await HandleAsync(new ListPlaygroundProjects.Filter(Sort: "-parts"));
        var secondPage = await HandleAsync(new ListPlaygroundProjects.Filter(Sort: "title", Page: 2, PageSize: 2));

        Assert.Multiple(() =>
        {
            // Bozza e progetto prendono il titolo generato ("Faro").
            Assert.That(byTitle.Value.Items.Select(i => i.Title), Is.EqualTo(new[] { "Castello", "Faro", "Faro" }));
            Assert.That(byParts.Value.Items.Select(i => i.PartCount), Is.EqualTo(new[] { 120, 7, 0 }));
            Assert.That(secondPage.Value.Items, Has.Count.EqualTo(1));
            Assert.That(secondPage.Value.TotalCount, Is.EqualTo(3));
        });
    }

    [TestCase("archived", null, null)]
    [TestCase(null, "random", null)]
    [TestCase(null, null, 0)]
    public async Task InvalidFilter_IsRejected(string? status, string? sort, int? page)
    {
        var result = await HandleAsync(new ListPlaygroundProjects.Filter(Status: status, Sort: sort, Page: page));

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
    }
}
