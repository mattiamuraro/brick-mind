using BrickMind.ApiService.Features.Dashboard;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Sets;
using BrickMind.Data.Users;

namespace BrickMind.ApiService.Tests.Features.Dashboard;

public class GetDashboardTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);

    private SqliteDatabase _database = null!;

    [SetUp]
    public void SetUp() => _database = new SqliteDatabase();

    [TearDown]
    public void TearDown() => _database.Dispose();

    [Test]
    public async Task UnknownUser_ReturnsNotFound()
    {
        var result = await HandleAsync(Guid.NewGuid());

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
    }

    [Test]
    public async Task EmptyCollection_ReturnsZeroStats()
    {
        var user = await AddUserAsync("Mario");

        var result = await HandleAsync(user.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.DisplayName, Is.EqualTo("Mario"));
            Assert.That(result.Value.Parts.Total, Is.Zero);
            Assert.That(result.Value.Parts.Top, Is.Empty);
            Assert.That(result.Value.Parts.EstimatedWeightGrams, Is.Zero);
            Assert.That(result.Value.Parts.EstimatedStackHeightMeters, Is.Zero);
            Assert.That(result.Value.Parts.EstimatedValueEur, Is.Zero);
        });
    }

    [Test]
    public async Task Stats_SumPartsAcrossSetsAndCopies_ExcludingSparesAndOtherUsers()
    {
        var user = await AddUserAsync("Mario");
        var other = await AddUserAsync("Luigi");
        await AddCatalogSetAsync("1-1", 30,
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 20, false, "https://img/3001.jpg"),
            CatalogSetPart.Create("3020", "Plate 2 x 4", "Black", "05131D", 10, false, null),
            CatalogSetPart.Create("3020", "Plate 2 x 4", "Black", "05131D", 50, true, null));
        await AddCatalogSetAsync("2-1", 15,
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", "C91A09", 5, false, null),
            CatalogSetPart.Create("3001", "Brick 2 x 4", "Blue", "0055BF", 10, false, null));
        await AddUserSetAsync(user.Id, "1-1", quantity: 2);
        await AddUserSetAsync(user.Id, "2-1", quantity: 1);
        await AddUserSetAsync(other.Id, "2-1", quantity: 5);

        var parts = (await HandleAsync(user.Id)).Value.Parts;

        Assert.Multiple(() =>
        {
            Assert.That(parts.Total, Is.EqualTo(30 * 2 + 15));
            Assert.That(parts.Top.Select(p => (p.PartNumber, p.ColorName, p.Quantity)), Is.EqualTo(new[]
            {
                ("3001", "Red", 45L),
                ("3020", "Black", 20L),
                ("3001", "Blue", 10L)
            }));
            Assert.That(parts.Top[0].ImageUrl, Is.EqualTo("https://img/3001.jpg"));
            Assert.That(parts.EstimatedWeightGrams, Is.EqualTo(Math.Round(55 * 2.29 + 20 * 0.955, 1)));
            Assert.That(parts.EstimatedStackHeightMeters, Is.EqualTo(Math.Round((55 * 9.6 + 20 * 3.2) / 1000, 2)));
            // Ogni pezzo valutato sfuso: Brick 2x4 0,196 €, Plate 2x4 0,112 €.
            Assert.That(parts.EstimatedValueEur, Is.EqualTo(55 * 0.196m + 20 * 0.112m));
        });
    }

    [Test]
    public async Task Stats_ReturnOnlyTopFive()
    {
        var user = await AddUserAsync("Mario");
        await AddCatalogSetAsync("1-1", 21, Enumerable.Range(1, 6)
            .Select(i => CatalogSetPart.Create($"p{i}", "Plate 1 x 1", "White", null, i, false, null))
            .ToArray());
        await AddUserSetAsync(user.Id, "1-1", quantity: 1);

        var top = (await HandleAsync(user.Id)).Value.Parts.Top;

        Assert.That(top.Select(p => p.PartNumber), Is.EqualTo(new[] { "p6", "p5", "p4", "p3", "p2" }));
    }

    [Test]
    public async Task SetsWithoutInventory_AreEstimatedWithDefaults()
    {
        var user = await AddUserAsync("Mario");
        await AddCatalogSetAsync("1-1", 100);
        await AddUserSetAsync(user.Id, "1-1", quantity: 3);

        var parts = (await HandleAsync(user.Id)).Value.Parts;

        Assert.Multiple(() =>
        {
            Assert.That(parts.Total, Is.EqualTo(300));
            Assert.That(parts.Top, Is.Empty);
            Assert.That(parts.EstimatedWeightGrams, Is.EqualTo(300 * PartEstimates.DefaultWeightGrams).Within(0.1));
            Assert.That(parts.EstimatedStackHeightMeters, Is.EqualTo(300 * PartEstimates.DefaultHeightMm / 1000).Within(0.01));
            Assert.That(parts.EstimatedValueEur, Is.EqualTo(300 * PartEstimates.DefaultPriceEur));
        });
    }

    private async Task<Result<GetDashboard.Response>> HandleAsync(Guid userId)
    {
        await using var context = _database.CreateContext();
        return await new GetDashboard.Handler(context).HandleAsync(new GetDashboard.Query(userId), CancellationToken.None);
    }

    private async Task<User> AddUserAsync(string name)
    {
        await using var context = _database.CreateContext();
        var user = User.Create($"{name}@example.com", name, Now);
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    private async Task AddCatalogSetAsync(string setNumber, int numParts, params CatalogSetPart[] parts)
    {
        await using var context = _database.CreateContext();
        var set = CatalogSet.Create(setNumber);
        set.Synchronize($"Set {setNumber}", 2026, numParts, null, true, [], parts, Now);
        context.CatalogSets.Add(set);
        await context.SaveChangesAsync();
    }

    private async Task AddUserSetAsync(Guid userId, string setNumber, int quantity)
    {
        await using var context = _database.CreateContext();
        context.UserSets.Add(UserSet.Create(userId, setNumber, quantity, null, Now));
        await context.SaveChangesAsync();
    }
}
