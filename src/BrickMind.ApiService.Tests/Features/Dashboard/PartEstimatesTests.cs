using BrickMind.ApiService.Features.Dashboard;

namespace BrickMind.ApiService.Tests.Features.Dashboard;

public class PartEstimatesTests
{
    [TestCase("Brick 2 x 4", 2.29, 9.6, 0.196)]
    [TestCase("Brick 1 x 1", 0.40, 9.6, 0.077)]
    [TestCase("Brick 1 x 2 x 3", 2.01, 28.8, 0.162)]
    [TestCase("Brick Round 2 x 2", 1.21, 9.6, 0.128)]
    [TestCase("Plate 2 x 4", 0.955, 3.2, 0.112)]
    [TestCase("plate 1 x 1", 0.15, 3.2, 0.049)]
    [TestCase("Tile 1 x 2 with Groove", 0.265, 3.2, 0.058)]
    public void KnownShapes_AreEstimatedFromStudsAndHeight(string name, double weight, double height, double price)
    {
        var estimate = PartEstimates.For(name);

        Assert.Multiple(() =>
        {
            Assert.That(estimate.WeightGrams, Is.EqualTo(weight).Within(0.001));
            Assert.That(estimate.HeightMm, Is.EqualTo(height).Within(0.001));
            Assert.That(estimate.PriceEur, Is.EqualTo((decimal)price));
        });
    }

    [TestCase("Minifig Torso")]
    [TestCase("Technic Pin with Friction Ridges")]
    [TestCase("Slope 45 2 x 2")]
    [TestCase("Bricklink 2 x 4")]
    [TestCase("")]
    public void UnknownShapes_UseDefaults(string name)
    {
        var estimate = PartEstimates.For(name);

        Assert.That(estimate, Is.EqualTo(new PartEstimates.Estimate(
            PartEstimates.DefaultWeightGrams, PartEstimates.DefaultHeightMm, PartEstimates.DefaultPriceEur)));
    }
}
