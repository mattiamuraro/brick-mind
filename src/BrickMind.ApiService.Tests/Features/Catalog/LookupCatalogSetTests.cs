using BrickMind.ApiService.Features.Catalog;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Features.Catalog;

public class LookupCatalogSetTests
{
    private SqliteDatabase _database = null!;
    private AppDbContext _dbContext = null!;
    private RecordingSource _source = null!;
    private LookupCatalogSet.Handler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _database = new SqliteDatabase();
        _dbContext = _database.CreateContext();
        _source = new RecordingSource();
        var store = new CatalogSetStore(
            _dbContext,
            _source,
            Options.Create(new CatalogOptions()),
            TimeProvider.System,
            NullLogger<CatalogSetStore>.Instance);
        _handler = new LookupCatalogSet.Handler(store);
    }

    [TearDown]
    public void TearDown()
    {
        _dbContext.Dispose();
        _database.Dispose();
    }

    [TestCase("")]
    [TestCase("75 192")]
    [TestCase("75192--1")]
    public async Task InvalidSetNumber_ReturnsValidationErrorWithoutCallingCatalog(string setNumber)
    {
        var result = await _handler.HandleAsync(new LookupCatalogSet.Query(setNumber, false), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(result.Error.ValidationErrors.Keys, Does.Contain("setNumber"));
            Assert.That(_source.Requested, Is.Empty);
        });
    }

    [Test]
    public async Task ValidSetNumber_IsNormalizedAndMapped()
    {
        var result = await _handler.HandleAsync(new LookupCatalogSet.Query(" 10001 ", false), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_source.Requested, Is.EqualTo(new[] { "10001-1" }));
            Assert.That(result.Value.SetNumber, Is.EqualTo("10001-1"));
            Assert.That(result.Value.Parts, Is.Not.Empty);
        });
    }

    [Test]
    public async Task Refresh_ForcesNewDownload()
    {
        await _handler.HandleAsync(new LookupCatalogSet.Query("10001", false), CancellationToken.None);
        await _handler.HandleAsync(new LookupCatalogSet.Query("10001", false), CancellationToken.None);
        await _handler.HandleAsync(new LookupCatalogSet.Query("10001", true), CancellationToken.None);

        Assert.That(_source.Requested, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task UnknownSet_ReturnsNotFound()
    {
        var result = await _handler.HandleAsync(new LookupCatalogSet.Query("99999", false), CancellationToken.None);

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
    }

    private sealed class RecordingSource : ISetCatalogSource
    {
        private readonly SampleSetCatalogSource _inner = new();

        public List<string> Requested { get; } = [];

        public Task<ExternalSetData?> FindAsync(string setNumber, CancellationToken cancellationToken)
        {
            Requested.Add(setNumber);
            return _inner.FindAsync(setNumber, cancellationToken);
        }
    }
}
