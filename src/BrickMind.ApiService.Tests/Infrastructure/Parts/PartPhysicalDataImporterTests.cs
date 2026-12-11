using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Tests.Features.Parts;
using BrickMind.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Infrastructure.Parts;

public class PartPhysicalDataImporterTests : PartsTestContext
{
    private sealed class RecordingSource(Func<string, ExternalPartPhysicalData?>? find = null, string? failOn = null)
        : IPartPhysicalDataSource
    {
        public List<string> Requested { get; } = [];

        public bool IsAvailable { get; init; } = true;

        public Task<ExternalPartPhysicalData?> FindAsync(string partNumber, CancellationToken cancellationToken)
        {
            Requested.Add(partNumber);
            if (partNumber == failOn)
            {
                throw new HttpRequestException("quota esaurita");
            }

            return Task.FromResult(find is null ? new ExternalPartPhysicalData(partNumber, 2.3m, 4, 2, 1) : find(partNumber));
        }
    }

    [SetUp]
    public void NoDelay() => Settings.PhysicalDataRequestDelay = TimeSpan.Zero;

    private PartPhysicalDataImporter Importer(AppDbContext context, IPartPhysicalDataSource source) =>
        new(context,
            new PartPhysicalDataStore(context, source, Options, Clock, NullLogger<PartPhysicalDataStore>.Instance),
            Options, Clock, NullLogger<PartPhysicalDataImporter>.Instance);

    private async Task<int> ImportAsync(IPartPhysicalDataSource source)
    {
        await using var context = Database.CreateContext();
        return await Importer(context, source).ImportAsync(CancellationToken.None);
    }

    [Test]
    public async Task ImportAsync_OwnedPartsFirst_ThenTheMostUsed()
    {
        await AddLooseAsync("3062a", 7, 2);
        Settings.PhysicalDataDailyLimit = 3;
        var source = new RecordingSource();

        var updated = await ImportAsync(source);

        Assert.Multiple(() =>
        {
            Assert.That(updated, Is.EqualTo(3));
            Assert.That(source.Requested, Is.EqualTo(new[] { "3062a", "3023", "3001" }));
        });
    }

    [Test]
    public async Task ImportAsync_SavesDataAndDoesNotRequestTheSamePartsAgain()
    {
        var source = new RecordingSource();
        await ImportAsync(source);

        await using (var context = Database.CreateContext())
        {
            var part = await context.CatalogParts.SingleAsync(p => p.PartNumber == "3001");
            Assert.Multiple(() =>
            {
                Assert.That(part.WeightGrams, Is.EqualTo(2.3m));
                Assert.That(part.PhysicalDataSyncedUtc, Is.EqualTo(Start));
            });
        }

        Clock.Advance(TimeSpan.FromDays(2));
        source.Requested.Clear();
        await ImportAsync(source);

        Assert.That(source.Requested, Is.Empty);
    }

    [Test]
    public async Task ImportAsync_UnknownPart_IsMarkedAsReadAnyway()
    {
        var source = new RecordingSource(find: _ => null);
        await ImportAsync(source);

        await using var context = Database.CreateContext();
        Assert.That(await context.CatalogParts.CountAsync(p => p.PhysicalDataSyncedUtc == null), Is.Zero);
    }

    [Test]
    public async Task ImportAsync_RespectsTheDailyLimitAcrossRuns()
    {
        Settings.PhysicalDataDailyLimit = 2;
        var source = new RecordingSource();

        await ImportAsync(source);
        Clock.Advance(TimeSpan.FromHours(12));
        var sameDay = await ImportAsync(source);
        Clock.Advance(TimeSpan.FromHours(13));
        var nextDay = await ImportAsync(source);

        Assert.Multiple(() =>
        {
            Assert.That(sameDay, Is.Zero);
            Assert.That(nextDay, Is.EqualTo(2));
            Assert.That(source.Requested, Is.EqualTo(new[] { "3023", "3001", "3020", "3062a" }));
        });
    }

    [Test]
    public async Task ImportAsync_SourceError_StopsTheRunAndKeepsWhatWasImported()
    {
        var source = new RecordingSource(failOn: "3001");

        var updated = await ImportAsync(source);

        await using var context = Database.CreateContext();
        Assert.Multiple(async () =>
        {
            Assert.That(updated, Is.EqualTo(1));
            Assert.That(source.Requested, Is.EqualTo(new[] { "3023", "3001" }));
            Assert.That(
                await context.CatalogParts.Where(p => p.PhysicalDataSyncedUtc != null).Select(p => p.PartNumber).ToListAsync(),
                Is.EqualTo(new[] { "3023" }));
        });
    }

    [Test]
    public async Task ImportAsync_StaleData_IsReadAgain()
    {
        Settings.PhysicalDataDailyLimit = 1;
        var source = new RecordingSource();
        await ImportAsync(source);

        Clock.Advance(Settings.PhysicalDataCacheDuration + TimeSpan.FromDays(1));
        Settings.PhysicalDataDailyLimit = 10;
        source.Requested.Clear();
        await ImportAsync(source);

        // Prima i pezzi mai letti, poi quelli scaduti.
        Assert.That(source.Requested, Is.EqualTo(new[] { "3001", "3020", "3062a", "99999pr0001", "3023" }));
    }

    [TestCase(0, true)]
    [TestCase(100, false)]
    public async Task ImportAsync_DisabledOrNoSource_DoesNothing(int limit, bool sourceAvailable)
    {
        Settings.PhysicalDataDailyLimit = limit;
        var source = new RecordingSource { IsAvailable = sourceAvailable };

        Assert.Multiple(async () =>
        {
            Assert.That(await ImportAsync(source), Is.Zero);
            Assert.That(source.Requested, Is.Empty);
        });
    }
}
