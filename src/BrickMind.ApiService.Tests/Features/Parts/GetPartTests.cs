using BrickMind.ApiService.Features.Parts;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Features.Parts;

public class GetPartTests : PartsTestContext
{
    private sealed class FakePhysicalSource(ExternalPartPhysicalData? data, bool available = true) : IPartPhysicalDataSource
    {
        public int Calls { get; private set; }

        public Exception? Failure { get; init; }

        public bool IsAvailable => available;

        public Task<ExternalPartPhysicalData?> FindAsync(string partNumber, CancellationToken cancellationToken)
        {
            Calls++;
            return Failure is null ? Task.FromResult(data) : Task.FromException<ExternalPartPhysicalData?>(Failure);
        }
    }

    private sealed class FakeMarket(bool available) : IPartMarketSource
    {
        public bool IsAvailable => available;

        public Task<PartMarketAvailability?> GetAsync(string partNumber, int colorId, CancellationToken cancellationToken) =>
            Task.FromResult<PartMarketAvailability?>(null);
    }

    private async Task<Result<GetPart.Response>> GetAsync(
        string partNumber,
        IPartPhysicalDataSource? physical = null,
        bool marketAvailable = false)
    {
        await using var context = Database.CreateContext();
        var store = new PartPhysicalDataStore(
            context, physical ?? new NoPartPhysicalDataSource(), Options, Clock, NullLogger<PartPhysicalDataStore>.Instance);
        var handler = new GetPart.Handler(context, store, new FakeMarket(marketAvailable), Options, Clock);
        return await handler.HandleAsync(new GetPart.Query(UserId, partNumber), CancellationToken.None);
    }

    private async Task<GetPart.Response> GetOkAsync(string partNumber, IPartPhysicalDataSource? physical = null, bool marketAvailable = false)
    {
        var result = await GetAsync(partNumber, physical, marketAvailable);
        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }

    [TestCase("nope")]
    [TestCase("30/01")]
    public async Task Get_UnknownOrInvalidPart_IsNotFound(string partNumber)
    {
        var result = await GetAsync(partNumber);

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
    }

    [Test]
    public async Task Get_Part_ReturnsCatalogDataStatusAndLinks()
    {
        var part = await GetOkAsync("3062a");

        Assert.Multiple(() =>
        {
            Assert.That(part.Name, Is.EqualTo("Brick Round 1 x 1 Solid Stud"));
            Assert.That(part.CategoryName, Is.EqualTo("Bricks Round and Cones"));
            Assert.That((part.YearFrom, part.YearTo), Is.EqualTo(((int?)1979, (int?)1995)));
            Assert.That(part.Status, Is.EqualTo(PartStatuses.Retired));
            Assert.That(part.InProductionSinceYear, Is.EqualTo(2025));
            Assert.That(part.Links.Rebrickable, Is.EqualTo("https://rebrickable.com/parts/3062a/"));
            Assert.That(part.Links.BrickLink, Is.EqualTo("https://www.bricklink.com/v2/catalog/catalogitem.page?P=3062a"));
        });
    }

    [Test]
    public async Task Get_Colors_ReportOfficialStoreAvailabilityFromProductionAndElementIds()
    {
        var brick = await GetOkAsync("3001");
        var retired = await GetOkAsync("3062a");
        var prototype = await GetOkAsync("99999pr0001");

        var red = brick.Colors.Single(c => c.Name == "Red");
        Assert.Multiple(() =>
        {
            Assert.That(red.Status, Is.EqualTo(PartStatuses.InProduction));
            Assert.That(red.OfficialStore, Is.EqualTo(OfficialStoreAvailability.Likely));
            Assert.That(red.ElementIds, Is.EqualTo(new[] { "300121" }));
            Assert.That(red.OfficialStoreUrl, Is.EqualTo("https://www.lego.com/it-it/pick-and-build/pick-a-brick?query=300121"));
            Assert.That(retired.Colors.Select(c => c.OfficialStore), Is.All.EqualTo(OfficialStoreAvailability.Unlikely));
            Assert.That(prototype.Colors.Single().OfficialStore, Is.EqualTo(OfficialStoreAvailability.Unknown));
        });
    }

    [Test]
    public async Task Get_Owned_SplitsSetAndLooseQuantitiesByColorAndOwnedColorsComeFirst()
    {
        await AddOwnedSetAsync("1-1", 3, SetPart("3001", "Brick 2 x 4", "White", 2), SetPart("3001", "Brick 2 x 4", "white", 1, isSpare: true));
        await AddLooseAsync("3001", 15, 4);
        await AddLooseAsync("3001", 0, 1);
        var other = await AddUserAsync("luigi");
        await AddLooseAsync("3001", 4, 50, other);

        var part = await GetOkAsync("3001");
        var white = part.Colors[0];

        Assert.Multiple(() =>
        {
            Assert.That(white.Name, Is.EqualTo("White"));
            Assert.That(white.Owned, Is.EqualTo(new GetPart.Owned(9, 4, 13)));
            Assert.That(part.Colors.Single(c => c.Name == "Black").Owned, Is.EqualTo(new GetPart.Owned(0, 1, 1)));
            Assert.That(part.Colors.Single(c => c.Name == "Red").Owned.Total, Is.Zero);
            Assert.That(part.Owned, Is.EqualTo(new GetPart.Owned(9, 5, 14)));
        });
    }

    [Test]
    public async Task Get_ColorOnlyInTheUsersSets_IsListedWithoutCatalogData()
    {
        await AddOwnedSetAsync("1-1", 1, SetPart("3001", "Brick 2 x 4", "Sand Green", 2));

        var sandGreen = (await GetOkAsync("3001")).Colors.Single(c => c.Name == "Sand Green");

        Assert.Multiple(() =>
        {
            Assert.That(sandGreen.ColorId, Is.Null);
            Assert.That(sandGreen.Status, Is.EqualTo(PartStatuses.Unknown));
            Assert.That(sandGreen.Owned.InSets, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Get_NoPhysicalSource_EstimatesWeightAndSizeFromTheName()
    {
        var physical = (await GetOkAsync("3001")).Physical!;

        Assert.Multiple(() =>
        {
            Assert.That(physical.IsEstimate, Is.True);
            Assert.That(physical.Source, Is.EqualTo(PartPhysicalData.EstimateSource));
            Assert.That((physical.WidthStuds, physical.LengthStuds, physical.HeightBricks), Is.EqualTo(((decimal?)2, (decimal?)4, (decimal?)1)));
            Assert.That((physical.WidthMm, physical.LengthMm, physical.HeightMm), Is.EqualTo(((decimal?)16, (decimal?)32, (decimal?)9.6m)));
            Assert.That(physical.WeightGrams, Is.EqualTo(2.29m));
        });
    }

    [Test]
    public async Task Get_UnrecognizedShapeWithoutSource_HasNoPhysicalData()
    {
        Assert.That((await GetOkAsync("99999pr0001")).Physical, Is.Null);
    }

    [Test]
    public async Task Get_PhysicalSource_SavesTheDataAndReusesItUntilItExpires()
    {
        var source = new FakePhysicalSource(new ExternalPartPhysicalData("3001", 2.32m, 4, 2, 1));

        var first = (await GetOkAsync("3001", source)).Physical!;
        Clock.Advance(TimeSpan.FromDays(10));
        await GetOkAsync("3001", source);
        Clock.Advance(Settings.PhysicalDataCacheDuration);
        await GetOkAsync("3001", source);

        await using var context = Database.CreateContext();
        var saved = await context.CatalogParts.SingleAsync(p => p.PartNumber == "3001");
        Assert.Multiple(() =>
        {
            Assert.That(first.IsEstimate, Is.False);
            Assert.That(first.Source, Is.EqualTo(PartPhysicalData.BrickLinkSource));
            Assert.That((first.WeightGrams, first.WidthStuds, first.LengthStuds, first.LengthMm), Is.EqualTo(((decimal?)2.32m, (decimal?)2, (decimal?)4, (decimal?)32)));
            Assert.That(saved.WeightGrams, Is.EqualTo(2.32m));
            Assert.That(source.Calls, Is.EqualTo(2), "riletto solo dopo la scadenza");
        });
    }

    [Test]
    public async Task Get_PhysicalSourceFails_FallsBackToTheEstimate()
    {
        var source = new FakePhysicalSource(null) { Failure = new HttpRequestException("down") };

        var part = await GetOkAsync("3001", source);

        Assert.That(part.Physical!.IsEstimate, Is.True);
    }

    [Test]
    public async Task Get_PartUnknownToTheSource_IsNotAskedAgainUntilExpiry()
    {
        var source = new FakePhysicalSource(null);

        await GetOkAsync("3001", source);
        var part = await GetOkAsync("3001", source);

        Assert.Multiple(() =>
        {
            Assert.That(source.Calls, Is.EqualTo(1));
            Assert.That(part.Physical!.IsEstimate, Is.True);
        });
    }

    [Test]
    public async Task Get_MarketConfigured_FlagsColorsWithABrickLinkColor()
    {
        var part = await GetOkAsync("3001", marketAvailable: true);
        var red = part.Colors.Single(c => c.Name == "Red");

        Assert.Multiple(() =>
        {
            Assert.That(part.MarketConfigured, Is.True);
            Assert.That(red.HasMarketData, Is.True);
            Assert.That(red.MarketUrl, Is.EqualTo("https://www.bricklink.com/v2/catalog/catalogitem.page?P=3001#T=S&C=5"));
        });
    }
}
