using BrickMind.ApiService.Infrastructure.Catalog;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class SetAvailabilityTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Test]
    public void RetiredAvailability_IsNotAvailable()
    {
        var set = new BricksetSet { Availability = "Retired", LaunchDate = Now.AddMonths(-2) };

        Assert.That(SetAvailability.Evaluate(set, Now), Is.False);
    }

    [Test]
    public void PastExitDate_IsNotAvailable()
    {
        var set = new BricksetSet { Availability = "Retail", LaunchDate = Now.AddYears(-3), ExitDate = Now.AddDays(-1) };

        Assert.That(SetAvailability.Evaluate(set, Now), Is.False);
    }

    [Test]
    public void FutureExitDate_IsAvailable()
    {
        var set = new BricksetSet { LaunchDate = Now.AddYears(-5), ExitDate = Now.AddMonths(3) };

        Assert.That(SetAvailability.Evaluate(set, Now), Is.True);
    }

    [Test]
    public void StillOnSaleOnLegoCom_IsAvailable()
    {
        var set = new BricksetSet
        {
            LaunchDate = Now.AddYears(-6),
            LegoCom = new Dictionary<string, BricksetRegionInfo>
            {
                ["US"] = new() { DateFirstAvailable = Now.AddYears(-6), DateLastAvailable = Now.AddYears(-4) },
                ["DE"] = new() { DateFirstAvailable = Now.AddYears(-6) }
            }
        };

        Assert.That(SetAvailability.Evaluate(set, Now), Is.True);
    }

    [Test]
    public void RecentLaunchWithoutExitDate_IsAvailable()
    {
        var set = new BricksetSet { LaunchDate = Now.AddMonths(-8) };

        Assert.That(SetAvailability.Evaluate(set, Now), Is.True);
    }

    [Test]
    public void OldLaunchWithoutOtherInfo_IsUnknown()
    {
        var set = new BricksetSet { LaunchDate = Now.AddYears(-10) };

        Assert.That(SetAvailability.Evaluate(set, Now), Is.Null);
    }

    [Test]
    public void FutureLaunch_IsUnknown()
    {
        var set = new BricksetSet { LaunchDate = Now.AddMonths(2) };

        Assert.That(SetAvailability.Evaluate(set, Now), Is.Null);
    }
}
