using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.Data;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data.Sets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class CatalogSetStoreTests
{
    private const string SetNumber = "75192-1";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromDays(7);

    private SqliteDatabase _database = null!;
    private AppDbContext _dbContext = null!;
    private FakeSource _source = null!;
    private FakeTimeProvider _time = null!;
    private CatalogSetStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _database = new SqliteDatabase();
        _dbContext = _database.CreateContext();
        _source = new FakeSource();
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));
        _store = new CatalogSetStore(
            _dbContext,
            _source,
            Options.Create(new CatalogOptions { CacheDuration = CacheDuration }),
            _time,
            NullLogger<CatalogSetStore>.Instance);
    }

    [TearDown]
    public void TearDown()
    {
        _dbContext.Dispose();
        _database.Dispose();
    }

    private static ExternalSetData Data(string name = "Millennium Falcon", bool? isAvailable = true, int parts = 2) =>
        new(
            SetNumber,
            name,
            2017,
            7541,
            "https://img/cover.jpg",
            isAvailable,
            ["https://img/cover.jpg", "https://img/extra.jpg"],
            Enumerable.Range(1, parts)
                .Select(i => new ExternalSetPart($"p{i}", $"Part {i}", "Red", "C91A09", i, false, null))
                .ToList());

    private Task<Result<CatalogSet>> GetAsync(bool forceRefresh = false, CancellationToken cancellationToken = default) =>
        _store.GetOrSynchronizeAsync(SetNumber, forceRefresh, cancellationToken);

    private CatalogSet? LoadFromDatabase()
    {
        using var context = _database.CreateContext();
        return context.CatalogSets
            .Include(s => s.Images)
            .Include(s => s.Parts)
            .AsSplitQuery()
            .SingleOrDefault(s => s.SetNumber == SetNumber);
    }

    private async Task SeedAsync(ExternalSetData data)
    {
        _source.Next = data;
        Assert.That((await GetAsync()).IsSuccess, Is.True);
        _source.Calls = 0;
        _dbContext.ChangeTracker.Clear();
    }

    [Test]
    public async Task NotCached_DownloadsAndPersistsSet()
    {
        _source.Next = Data();

        var result = await GetAsync();

        var saved = LoadFromDatabase();
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(_source.Calls, Is.EqualTo(1));
            Assert.That(saved, Is.Not.Null);
            Assert.That(saved!.NumParts, Is.EqualTo(7541));
            Assert.That(saved.IsAvailable, Is.True);
            Assert.That(saved.LastSyncedUtc, Is.EqualTo(_time.GetUtcNow().UtcDateTime));
            Assert.That(saved.Images.OrderBy(i => i.SortOrder).Select(i => i.Url),
                Is.EqualTo(new[] { "https://img/cover.jpg", "https://img/extra.jpg" }));
            Assert.That(saved.Parts, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task CachedAndFresh_DoesNotCallSource()
    {
        await SeedAsync(Data());
        _time.Advance(CacheDuration - TimeSpan.FromMinutes(1));

        var result = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Parts, Has.Count.EqualTo(2));
            Assert.That(_source.Calls, Is.Zero);
        });
    }

    [Test]
    public async Task CachedAndFresh_IsReadWithoutTracking()
    {
        await SeedAsync(Data(parts: 3));

        var result = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Parts, Has.Count.EqualTo(3));
            Assert.That(_dbContext.ChangeTracker.Entries(), Is.Empty, "nessuno modifica il set: niente tracciamento");
        });
    }

    [Test]
    public async Task Summary_CachedAndFresh_DoesNotCallSourceNorLoadParts()
    {
        await SeedAsync(Data(parts: 3));

        var result = await _store.GetSummaryOrSynchronizeAsync(SetNumber, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(new CatalogSetSummary(
                SetNumber, "Millennium Falcon", 2017, 7541, "https://img/cover.jpg", true)));
            Assert.That(_source.Calls, Is.Zero);
            Assert.That(_dbContext.ChangeTracker.Entries(), Is.Empty);
        });
    }

    [Test]
    public async Task Summary_NotCached_DownloadsAndPersistsSet()
    {
        _source.Next = Data(parts: 2);

        var result = await _store.GetSummaryOrSynchronizeAsync(SetNumber, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(_source.Calls, Is.EqualTo(1));
            Assert.That(LoadFromDatabase()!.Parts, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task Summary_CachedAndStale_Refreshes()
    {
        await SeedAsync(Data());
        _time.Advance(CacheDuration + TimeSpan.FromMinutes(1));
        _source.Next = Data(name: "Millennium Falcon UCS");

        var result = await _store.GetSummaryOrSynchronizeAsync(SetNumber, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Name, Is.EqualTo("Millennium Falcon UCS"));
            Assert.That(_source.Calls, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CachedAndStale_RefreshesAndReplacesParts()
    {
        await SeedAsync(Data());
        _time.Advance(CacheDuration);
        _source.Next = Data(name: "Millennium Falcon (2024)", isAvailable: false, parts: 3);

        var result = await GetAsync();

        var saved = LoadFromDatabase();
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_source.Calls, Is.EqualTo(1));
            Assert.That(saved!.Name, Is.EqualTo("Millennium Falcon (2024)"));
            Assert.That(saved.IsAvailable, Is.False);
            Assert.That(saved.LastSyncedUtc, Is.EqualTo(_time.GetUtcNow().UtcDateTime));
            Assert.That(saved.Parts.Select(p => p.PartNumber), Is.EquivalentTo(new[] { "p1", "p2", "p3" }));
        });

        // Le righe precedenti vengono eliminate, non lasciate orfane.
        using var context = _database.CreateContext();
        Assert.That(context.Set<CatalogSetPart>().Count(), Is.EqualTo(3));
        Assert.That(context.Set<CatalogSetImage>().Count(), Is.EqualTo(2));
    }

    [Test]
    public async Task ForceRefresh_CallsSourceEvenWhenFresh()
    {
        await SeedAsync(Data());
        _source.Next = Data(name: "Aggiornato");

        var result = await GetAsync(forceRefresh: true);

        Assert.Multiple(() =>
        {
            Assert.That(_source.Calls, Is.EqualTo(1));
            Assert.That(result.Value.Name, Is.EqualTo("Aggiornato"));
            Assert.That(LoadFromDatabase()!.Name, Is.EqualTo("Aggiornato"));
        });
    }

    [Test]
    public async Task NotCachedAndNotFound_ReturnsNotFound()
    {
        _source.Next = null;

        var result = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result.Error.Code, Is.EqualTo("Sets.NotFoundInCatalog"));
            Assert.That(LoadFromDatabase(), Is.Null);
        });
    }

    [Test]
    public async Task CachedButNoLongerFound_KeepsCachedCopy()
    {
        await SeedAsync(Data());
        _source.Next = null;

        var result = await GetAsync(forceRefresh: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Name, Is.EqualTo("Millennium Falcon"));
        });
    }

    [TestCase(typeof(HttpRequestException))]
    [TestCase(typeof(CatalogNotConfiguredException))]
    [TestCase(typeof(TaskCanceledException))]
    public async Task NotCachedAndSourceFails_ReturnsUnavailable(Type exceptionType)
    {
        _source.Exception = (Exception)Activator.CreateInstance(exceptionType, "errore")!;

        var result = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Unavailable));
            Assert.That(result.Error.Code, Is.EqualTo("Sets.CatalogUnavailable"));
        });
    }

    [Test]
    public async Task CachedAndSourceFails_ReturnsCachedCopy()
    {
        await SeedAsync(Data());
        _time.Advance(CacheDuration * 2);
        _source.Exception = new HttpRequestException("timeout");

        var result = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Name, Is.EqualTo("Millennium Falcon"));
            Assert.That(result.Value.Parts, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void RequestCancelled_PropagatesCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _source.Exception = new OperationCanceledException(cts.Token);

        Assert.That(async () => await GetAsync(cancellationToken: cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task ConcurrentInsertOfSameSet_ReturnsTheStoredCopy()
    {
        // Mentre questa richiesta interroga il catalogo, un'altra salva lo stesso set.
        _source.Next = Data(name: "Dalla richiesta corrente");
        _source.BeforeReturn = () =>
        {
            using var other = _database.CreateContext();
            var set = CatalogSet.Create(SetNumber);
            set.Synchronize("Dalla richiesta concorrente", 2017, 7541, null, true, [], [], DateTime.UtcNow);
            other.CatalogSets.Add(set);
            other.SaveChanges();
        };

        var result = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Name, Is.EqualTo("Dalla richiesta concorrente"));
            Assert.That(_dbContext.ChangeTracker.Entries().Count(e => e.State != EntityState.Unchanged), Is.Zero);
        });
    }

    private sealed class FakeSource : ISetCatalogSource
    {
        public ExternalSetData? Next { get; set; }

        public Exception? Exception { get; set; }

        public Action? BeforeReturn { get; set; }

        public int Calls { get; set; }

        public Task<ExternalSetData?> FindAsync(string setNumber, CancellationToken cancellationToken)
        {
            Calls++;
            if (Exception is not null)
            {
                throw Exception;
            }

            BeforeReturn?.Invoke();
            return Task.FromResult(Next);
        }
    }
}
