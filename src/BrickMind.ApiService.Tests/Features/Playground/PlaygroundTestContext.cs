using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data;
using BrickMind.Data.Playground;
using BrickMind.Data.Sets;
using BrickMind.Data.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BrickMind.ApiService.Tests.Features.Playground;

/// <summary>
/// Database, utente, orologio, progettista e coda dei lavori condivisi dai test delle slice del Playground.
/// NUnit usa un'istanza della classe per tutti i test: tutto è ricreato per ognuno.
/// </summary>
public abstract class PlaygroundTestContext
{
    protected static readonly DateTime Start = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    protected SqliteDatabase Database { get; private set; } = null!;

    protected FakeTimeProvider Clock { get; private set; } = null!;

    protected FakeBuildDesigner Designer { get; private set; } = null!;

    protected FakeBuildEngine Engine { get; private set; } = null!;

    protected Guid UserId { get; private set; }

    protected PlaygroundJobQueue Queue { get; private set; } = null!;

    /// <summary>Opzioni delle slice che accodano lavori: senza limite di lavori per utente (i test dedicati lo impostano).</summary>
    protected PlaygroundOptions JobSettings { get; private set; } = null!;

    /// <summary>Immagini già disegnate (nuova per ogni test).</summary>
    protected PlaygroundImageCache Images { get; private set; } = null!;

    protected IOptions<PlaygroundOptions> JobOptions => Microsoft.Extensions.Options.Options.Create(JobSettings);

    [SetUp]
    public async Task SetUpContext()
    {
        Database = new SqliteDatabase();
        Clock = new FakeTimeProvider(Start);
        Designer = new FakeBuildDesigner();
        Engine = new FakeBuildEngine();
        Queue = new PlaygroundJobQueue();
        JobSettings = new PlaygroundOptions { MaxActiveJobsPerUser = 0 };
        Images = new PlaygroundImageCache(Microsoft.Extensions.Options.Options.Create(new PlaygroundOptions()));
        UserId = (await AddUserAsync("mario")).Id;
    }

    [TearDown]
    public void TearDownContext()
    {
        Images.Dispose();
        Database.Dispose();
    }

    protected async Task<User> AddUserAsync(string name)
    {
        await using var context = Database.CreateContext();
        var user = User.Create($"{name}-{Guid.NewGuid():N}@example.com", name, Start);
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    /// <summary>Aggiunge alla collezione dell'utente un set con i pezzi indicati.</summary>
    protected async Task AddOwnedSetAsync(string setNumber, int copies, params CatalogSetPart[] parts) =>
        await AddOwnedSetAsync(UserId, setNumber, copies, parts);

    protected async Task AddOwnedSetAsync(Guid userId, string setNumber, int copies, params CatalogSetPart[] parts)
    {
        await using var context = Database.CreateContext();
        if (await context.CatalogSets.FindAsync(setNumber) is null)
        {
            var set = CatalogSet.Create(setNumber);
            set.Synchronize($"Set {setNumber}", 2026, parts.Sum(p => p.Quantity), null, true, [], parts, Start);
            context.CatalogSets.Add(set);
        }

        context.UserSets.Add(UserSet.Create(userId, setNumber, copies, null, Start));
        await context.SaveChangesAsync();
    }

    /// <summary>Salva un progetto preparato con <paramref name="configure"/> (stato iniziale: ideazione con un messaggio).</summary>
    protected async Task<PlaygroundProject> AddProjectAsync(
        Action<PlaygroundProject>? configure = null,
        Guid? userId = null,
        string title = "Faro",
        bool useOwnedPartsOnly = false,
        bool highlightMissingParts = false)
    {
        await using var context = Database.CreateContext();
        var project = PlaygroundProject.Create(userId ?? UserId, title, useOwnedPartsOnly, highlightMissingParts, Start);
        project.AddMessage(PlaygroundMessageRole.User, "Vorrei un faro", Start);
        project.AddMessage(PlaygroundMessageRole.Assistant, "Quanto alto?", Start);
        configure?.Invoke(project);
        context.PlaygroundProjects.Add(project);
        await context.SaveChangesAsync();
        return project;
    }

    protected static void WithDraft(PlaygroundProject project) =>
        project.SetDraft(DesignJson.Serialize(FakeBuildDesigner.Draft), "Faro", 120, "C91A09", Start);

    protected static void Completed(PlaygroundProject project)
    {
        WithDraft(project);
        project.Complete(DesignJson.Serialize(FakeBuildDesigner.Plan), "Faro", FakeBuildDesigner.Plan.PartCount, "C91A09", Start);
    }

    protected PartInventory Inventory(AppDbContext context) => new(context);

    protected RunPlaygroundJob.Handler Runner(AppDbContext context, int maxAttempts = 3) =>
        new(
            context,
            Designer,
            Engine,
            Inventory(context),
            Queue,
            Options.Create(new PlaygroundOptions { MaxDesignAttempts = maxAttempts }),
            Clock,
            NullLogger<RunPlaygroundJob.Handler>.Instance);

    /// <summary>Esegue il lavoro in background richiesto per il progetto, come farebbe il servizio.</summary>
    protected async Task<Result> RunJobAsync(Guid projectId, int maxAttempts = 3)
    {
        await using var context = Database.CreateContext();
        return await Runner(context, maxAttempts).HandleAsync(projectId, CancellationToken.None);
    }

    /// <summary>Il progetto come lo vede il client dopo una nuova lettura.</summary>
    protected async Task<PlaygroundProjectDetails> DetailsAsync(Guid projectId)
    {
        await using var context = Database.CreateContext();
        var project = await PlaygroundProjects.FindAsync(context, UserId, projectId, CancellationToken.None);
        return await PlaygroundProjectDetails.CreateAsync(context, project!, Inventory(context), CancellationToken.None);
    }

    /// <summary>Progetti accodati per la corsia (in ordine).</summary>
    protected IReadOnlyList<Guid> Queued(PlaygroundJobLane lane)
    {
        var ids = new List<Guid>();
        while (Queue.TryRead(lane, out var id))
        {
            ids.Add(id);
        }

        return ids;
    }
}
