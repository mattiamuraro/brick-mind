using BrickMind.ApiService.Features.Catalog;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data;
using BrickMind.Data.Sets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Features.Catalog;

public class GetSetPriceComparisonTests
{
    private SqliteDatabase _database = null!;
    private AppDbContext _dbContext = null!;
    private GetSetPriceComparison.Handler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _database = new SqliteDatabase();
        _dbContext = _database.CreateContext();
        var store = new CatalogSetStore(
            _dbContext,
            new SampleSetCatalogSource(),
            Options.Create(new CatalogOptions()),
            TimeProvider.System,
            NullLogger<CatalogSetStore>.Instance);
        _handler = new GetSetPriceComparison.Handler(store, new SampleSetPriceSource());
    }

    [TearDown]
    public void TearDown()
    {
        _dbContext.Dispose();
        _database.Dispose();
    }

    [Test]
    public async Task ReturnsRetailCollectorAndLoosePartsPrices()
    {
        var result = await _handler.HandleAsync(new GetSetPriceComparison.Query("10002"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.SetNumber, Is.EqualTo("10002-1"));
            Assert.That(result.Value.Retail?.Amount, Is.EqualTo(199.99m));
            Assert.That(result.Value.Collector?.NewAverage, Is.EqualTo(349.90m));
            // 1150 × Brick 2 x 4 (0,196 €) + 1150 × Plate 2 x 4 (0,112 €); i ricambi sono esclusi.
            Assert.That(result.Value.LooseParts, Is.EqualTo(new GetSetPriceComparison.LoosePartsPrice(
                354.20m, "EUR", 2300, 0, "Stima su listino LEGO Pick a Brick")));
        });
    }

    [Test]
    public async Task WithoutMarketPrices_StillReturnsLooseParts()
    {
        var result = await _handler.HandleAsync(new GetSetPriceComparison.Query("10004-1"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Retail, Is.Null);
            Assert.That(result.Value.Collector, Is.Null);
            Assert.That(result.Value.LooseParts.Amount, Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task InvalidSetNumber_ReturnsValidationError()
    {
        var result = await _handler.HandleAsync(new GetSetPriceComparison.Query("75 192"), CancellationToken.None);

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
    }

    [Test]
    public async Task UnknownSet_ReturnsNotFound()
    {
        var result = await _handler.HandleAsync(new GetSetPriceComparison.Query("99999"), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo("Sets.NotFoundInCatalog"));
    }

    [Test]
    public void EstimateLooseParts_UnrecognizedAndMissingParts_UseAveragePrice()
    {
        var set = CatalogSet.Create("1-1");
        set.Synchronize(
            "Test",
            2020,
            numParts: 15,
            imageUrl: null,
            isAvailable: null,
            imageUrls: [],
            parts:
            [
                CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", null, 5, false, null),
                CatalogSetPart.Create("973", "Minifig Torso", "Red", null, 3, false, null),
                CatalogSetPart.Create("3001", "Brick 2 x 4", "Red", null, 4, true, null)
            ],
            DateTime.UtcNow);

        var loose = GetSetPriceComparison.Handler.EstimateLooseParts(set);

        Assert.Multiple(() =>
        {
            // 5 × 0,196 € + 3 × 0,10 € (non riconosciuti) + 7 × 0,10 € (fuori inventario).
            Assert.That(loose.Amount, Is.EqualTo(1.98m));
            Assert.That(loose.PartCount, Is.EqualTo(15));
            Assert.That(loose.EstimatedPartCount, Is.EqualTo(10));
        });
    }
}
