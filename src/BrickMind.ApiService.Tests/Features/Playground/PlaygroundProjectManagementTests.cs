using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>Lettura, modifica ed eliminazione dei progetti.</summary>
public class PlaygroundProjectManagementTests : PlaygroundTestContext
{
    private async Task<Result<PlaygroundProjectDetails>> GetAsync(Guid id, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new GetPlaygroundProject.Handler(context, Inventory(context))
            .HandleAsync(new GetPlaygroundProject.Query(userId ?? UserId, id), CancellationToken.None);
    }

    private async Task<Result<PlaygroundProjectDetails>> UpdateAsync(Guid id, UpdatePlaygroundProject.Command command)
    {
        await using var context = Database.CreateContext();
        return await new UpdatePlaygroundProject.Handler(context, Inventory(context), new UpdatePlaygroundProject.Validator(), Clock)
            .HandleAsync(UserId, id, command, CancellationToken.None);
    }

    private async Task<Result> DeleteAsync(Guid id, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        return await new DeletePlaygroundProject.Handler(context, Queue)
            .HandleAsync(new DeletePlaygroundProject.Command(userId ?? UserId, id), CancellationToken.None);
    }

    [Test]
    public async Task Get_ReturnsMessagesInConversationOrder()
    {
        var project = await AddProjectAsync(p => p.AddMessage(PlaygroundMessageRole.User, "Alto 30 cm", Start));

        var result = await GetAsync(project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Messages.Select(m => m.Content), Is.EqualTo(new[] { "Vorrei un faro", "Quanto alto?", "Alto 30 cm" }));
            Assert.That(result.Value.Messages.Select(m => m.Role), Is.EqualTo(new[] { "user", "assistant", "user" }));
            Assert.That(result.Value.Draft, Is.Null);
            Assert.That(result.Value.Build, Is.Null);
        });
    }

    [Test]
    public async Task Get_OtherUsersProject_IsNotFound()
    {
        var other = await AddUserAsync("luigi");
        var project = await AddProjectAsync(userId: other.Id);

        var result = await GetAsync(project.Id);

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.NotFound));
    }

    [Test]
    public async Task Update_RenamesAndChangesOptions()
    {
        var project = await AddProjectAsync();
        Clock.Advance(TimeSpan.FromHours(1));

        var result = await UpdateAsync(project.Id, new UpdatePlaygroundProject.Command(" Faro del porto ", true, true));

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Title, Is.EqualTo("Faro del porto"));
            Assert.That(result.Value.UseOwnedPartsOnly, Is.True);
            Assert.That(result.Value.HighlightMissingParts, Is.True);
            Assert.That(result.Value.UpdatedAtUtc, Is.EqualTo(Start.AddHours(1)));
        });
    }

    [Test]
    public async Task Update_CompletedProject_AllowsHighlightButNotOwnedPartsConstraint()
    {
        var project = await AddProjectAsync(Completed);

        var highlight = await UpdateAsync(project.Id, new UpdatePlaygroundProject.Command("Faro", false, true));
        var constraint = await UpdateAsync(project.Id, new UpdatePlaygroundProject.Command("Faro", true, true));

        Assert.Multiple(() =>
        {
            Assert.That(highlight.Value.Build!.Availability, Is.Not.Null);
            Assert.That(highlight.Value.Build.Version, Is.EqualTo(1));
            Assert.That(constraint.Error, Is.EqualTo(PlaygroundErrors.OwnedPartsLocked));
        });
    }

    [Test]
    public async Task Update_DuringTheBuild_TheOwnedPartsConstraintIsLocked()
    {
        var project = await AddProjectAsync(p =>
        {
            WithDraft(p);
            p.RequestJob(PlaygroundJobKind.Build, Start);
        });

        var renamed = await UpdateAsync(project.Id, new UpdatePlaygroundProject.Command("Faro nuovo", false, true));
        var constraint = await UpdateAsync(project.Id, new UpdatePlaygroundProject.Command("Faro", true, true));

        Assert.Multiple(() =>
        {
            Assert.That(renamed.Value.Title, Is.EqualTo("Faro nuovo"));
            Assert.That(constraint.Error, Is.EqualTo(PlaygroundErrors.Building));
        });
    }

    [Test]
    public async Task Update_BlankTitle_IsInvalid()
    {
        var project = await AddProjectAsync();

        var result = await UpdateAsync(project.Id, new UpdatePlaygroundProject.Command(" ", false, false));

        Assert.That(result.Error.ValidationErrors, Does.ContainKey("Title"));
    }

    [Test]
    public async Task Delete_RemovesProjectAndMessages()
    {
        var project = await AddProjectAsync();

        var result = await DeleteAsync(project.Id);

        await using var context = Database.CreateContext();
        Assert.Multiple(async () =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(await context.PlaygroundProjects.CountAsync(), Is.Zero);
            Assert.That(await context.Set<PlaygroundMessage>().CountAsync(), Is.Zero);
        });
    }

    [Test]
    public async Task Delete_OtherUsersProject_IsNotFound()
    {
        var other = await AddUserAsync("luigi");
        var project = await AddProjectAsync(userId: other.Id);

        var result = await DeleteAsync(project.Id);

        Assert.That(result.Error, Is.EqualTo(PlaygroundErrors.NotFound));
    }
}
