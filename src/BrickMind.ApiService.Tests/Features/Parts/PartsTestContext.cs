using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data;
using BrickMind.Data.Parts;
using BrickMind.Data.Sets;
using BrickMind.Data.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BrickMind.ApiService.Tests.Features.Parts;

/// <summary>
/// Database con il catalogo dei pezzi di esempio (importato con l'importer reale), un utente e un orologio fisso.
/// Con l'anno 2026 e due anni di produzione: in produzione i pezzi usciti dal 2025, ritirato <c>3062a</c>
/// (ultimo set nel 1995), stato non noto per <c>99999pr0001</c> (mai in un set).
/// </summary>
public abstract class PartsTestContext
{
    protected static readonly DateTime Start = new(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);

    protected SqliteDatabase Database { get; private set; } = null!;

    protected FakeTimeProvider Clock { get; private set; } = null!;

    protected Guid UserId { get; private set; }

    protected PartsCatalogOptions Settings { get; private set; } = null!;

    protected IOptions<PartsCatalogOptions> Options => Microsoft.Extensions.Options.Options.Create(Settings);

    [SetUp]
    public async Task SetUpContext()
    {
        Database = new SqliteDatabase();
        Clock = new FakeTimeProvider(Start);
        Settings = new PartsCatalogOptions();
        UserId = await AddUserAsync("mario");

        await using var context = Database.CreateContext();
        await Importer(context, new SamplePartsCatalogSource(Clock)).ImportAsync(force: false, CancellationToken.None);
    }

    [TearDown]
    public void TearDownContext() => Database.Dispose();

    protected PartsCatalogImporter Importer(AppDbContext context, IPartsCatalogSource source) =>
        new(context, source, Options, Clock, NullLogger<PartsCatalogImporter>.Instance);

    protected async Task<Guid> AddUserAsync(string name)
    {
        await using var context = Database.CreateContext();
        var user = User.Create($"{name}-{Guid.NewGuid():N}@example.com", name, Start);
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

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

    protected async Task AddLooseAsync(string partNumber, int colorId, int quantity, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        context.UserParts.Add(UserPart.Create(userId ?? UserId, partNumber, colorId, quantity, Start));
        await context.SaveChangesAsync();
    }

    protected static CatalogSetPart SetPart(string partNumber, string name, string colorName, int quantity, bool isSpare = false) =>
        CatalogSetPart.Create(partNumber, name, colorName, null, quantity, isSpare, null);
}
