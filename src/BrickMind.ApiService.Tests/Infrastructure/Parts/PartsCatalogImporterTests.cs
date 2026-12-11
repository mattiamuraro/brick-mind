using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Tests.Features.Parts;
using BrickMind.Data.Parts;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Tests.Infrastructure.Parts;

/// <summary>Il contesto importa già una volta il catalogo di esempio (firma <see cref="SamplePartsCatalogSource.Signature"/>).</summary>
public class PartsCatalogImporterTests : PartsTestContext
{
    private sealed class FakeSource(string? signature, PartsCatalogSnapshot snapshot) : IPartsCatalogSource
    {
        public int Loads { get; private set; }

        public Exception? Failure { get; init; }

        public string Name => "Fake";

        public Task<string?> GetSignatureAsync(CancellationToken cancellationToken) => Task.FromResult(signature);

        public Task<PartsCatalogSnapshot> LoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return Failure is null ? Task.FromResult(snapshot) : Task.FromException<PartsCatalogSnapshot>(Failure);
        }
    }

    private static PartsCatalogSnapshot Snapshot(params ImportedPart[] parts) =>
        new([new ImportedCategory(11, "Bricks (renamed)")], [new ImportedColor(4, "Red", "c91a09", false, null)], parts);

    private async Task<PartsImportOutcome> ImportAsync(IPartsCatalogSource source, bool force = false)
    {
        await using var context = Database.CreateContext();
        return await Importer(context, source).ImportAsync(force, CancellationToken.None);
    }

    private async Task<PartsImportState> StateAsync()
    {
        await using var context = Database.CreateContext();
        return await context.PartsImportStates.SingleAsync();
    }

    [Test]
    public async Task Import_FirstRun_SavesPartsColorsCategoriesAndState()
    {
        await using var context = Database.CreateContext();
        var brick = await context.CatalogParts.Include(p => p.Colors).SingleAsync(p => p.PartNumber == "3001");
        var state = await context.PartsImportStates.SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(context.CatalogParts.Count(), Is.EqualTo(5));
            Assert.That(context.CatalogColors.Count(), Is.EqualTo(5));
            Assert.That(context.CatalogPartCategories.Count(), Is.EqualTo(4));
            Assert.That(brick.Colors.Select(c => c.ColorId), Is.EquivalentTo(new[] { 0, 4, 15 }));
            Assert.That(brick.Colors.Single(c => c.ColorId == 4).GetElementIds(), Is.EqualTo(new[] { "300121" }));
            Assert.That(state.LastImportedUtc, Is.EqualTo(Start));
            Assert.That(state.SourceSignature, Is.EqualTo(SamplePartsCatalogSource.Signature));
            Assert.That((state.PartCount, state.ColorCount), Is.EqualTo((5, 5)));
            Assert.That(state.LeaseUntilUtc, Is.Null);
        });
    }

    [Test]
    public async Task Import_SameSignature_SkipsTheDownload()
    {
        var source = new FakeSource(SamplePartsCatalogSource.Signature, Snapshot());
        Clock.Advance(TimeSpan.FromDays(1));

        var outcome = await ImportAsync(source);
        var state = await StateAsync();

        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(PartsImportOutcome.Unchanged));
            Assert.That(source.Loads, Is.Zero);
            Assert.That(state.LastCheckedUtc, Is.EqualTo(Start.AddDays(1)));
            Assert.That(state.LastImportedUtc, Is.EqualTo(Start));
        });
    }

    [Test]
    public async Task Import_SameSignatureButForced_ReimportsAnyway()
    {
        var source = new FakeSource(SamplePartsCatalogSource.Signature, Snapshot());

        Assert.That(await ImportAsync(source, force: true), Is.EqualTo(PartsImportOutcome.Imported));
        Assert.That(source.Loads, Is.EqualTo(1));
    }

    [Test]
    public async Task Import_ChangedData_UpdatesExistingPartsAndKeepsColorsMissingFromTheSource()
    {
        var updated = new ImportedPart(
            "3001", "Brick 2 x 4 (renamed)", 11, "Plastic", 1958, 2026, 9500, "https://cdn.example/3001.jpg",
            [new BrickMind.Data.Parts.CatalogPartColorData(4, 1958, 2026, 4100, null, ["6000001", "300121"])]);
        var source = new FakeSource("v2", Snapshot(updated));

        var outcome = await ImportAsync(source);

        await using var context = Database.CreateContext();
        var brick = await context.CatalogParts.Include(p => p.Colors).Include(p => p.Category).SingleAsync(p => p.PartNumber == "3001");
        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(PartsImportOutcome.Imported));
            Assert.That(brick.Name, Is.EqualTo("Brick 2 x 4 (renamed)"));
            Assert.That(brick.SetCount, Is.EqualTo(9500));
            Assert.That(brick.Category!.Name, Is.EqualTo("Bricks (renamed)"));
            Assert.That(brick.Colors.Single(c => c.ColorId == 4).GetElementIds(), Is.EqualTo(new[] { "6000001", "300121" }));
            // Bianco e nero non sono nella nuova esportazione: restano (potrebbero essere tra i pezzi sfusi di qualcuno).
            Assert.That(brick.Colors, Has.Count.EqualTo(3));
            Assert.That(context.CatalogParts.Count(), Is.EqualTo(5));
            Assert.That(context.CatalogColors.Single(c => c.Id == 4).BrickLinkId, Is.EqualTo(5), "id BrickLink già noto mantenuto");
        });
    }

    [Test]
    public async Task Import_PhysicalDataAlreadyRead_IsNotOverwritten()
    {
        await using (var context = Database.CreateContext())
        {
            var brick = await context.CatalogParts.SingleAsync(p => p.PartNumber == "3001");
            brick.UpdatePhysicalData("3001", 2.32m, 4, 2, 1, Start);
            await context.SaveChangesAsync();
        }

        await ImportAsync(new FakeSource("v2", Snapshot(new ImportedPart("3001", "Brick 2 x 4", 11, null, null, null, 0, null, []))));

        await using var check = Database.CreateContext();
        Assert.That((await check.CatalogParts.SingleAsync(p => p.PartNumber == "3001")).WeightGrams, Is.EqualTo(2.32m));
    }

    [Test]
    public async Task Import_LeaseHeldByAnotherInstance_ReturnsBusyWithoutImporting()
    {
        await using (var context = Database.CreateContext())
        {
            await context.PartsImportStates.ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseUntilUtc, Start.AddMinutes(30)));
        }

        var source = new FakeSource("v2", Snapshot());

        Assert.That(await ImportAsync(source), Is.EqualTo(PartsImportOutcome.Busy));
        Assert.That(source.Loads, Is.Zero);
    }

    [Test]
    public async Task Import_ExpiredLease_IsTakenOver()
    {
        await using (var context = Database.CreateContext())
        {
            await context.PartsImportStates.ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseUntilUtc, Start.AddMinutes(-1)));
        }

        Assert.That(await ImportAsync(new FakeSource("v2", Snapshot())), Is.EqualTo(PartsImportOutcome.Imported));
        Assert.That((await StateAsync()).LeaseUntilUtc, Is.Null);
    }

    [Test]
    public async Task Import_SourceFails_RecordsTheErrorReleasesTheLeaseAndKeepsTheCatalog()
    {
        var source = new FakeSource("v2", Snapshot()) { Failure = new HttpRequestException("CDN down") };

        Assert.That(async () => await ImportAsync(source), Throws.TypeOf<HttpRequestException>());

        var state = await StateAsync();
        await using var context = Database.CreateContext();
        Assert.Multiple(() =>
        {
            Assert.That(state.LastError, Is.EqualTo("CDN down"));
            Assert.That(state.LastImportedUtc, Is.EqualTo(Start));
            Assert.That(state.SourceSignature, Is.EqualTo(SamplePartsCatalogSource.Signature));
            Assert.That(state.LeaseUntilUtc, Is.Null);
            Assert.That(context.CatalogParts.Count(), Is.EqualTo(5));
        });
    }

    [Test]
    public async Task Import_SmallBatches_ImportsEveryPart()
    {
        Settings.ImportBatchSize = 2;
        using var fresh = new TestDoubles.SqliteDatabase();
        await using var context = fresh.CreateContext();

        await Importer(context, new SamplePartsCatalogSource(Clock)).ImportAsync(force: false, CancellationToken.None);

        Assert.That(context.CatalogParts.Count(), Is.EqualTo(5));
    }
}
