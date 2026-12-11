using BrickMind.ApiService.Infrastructure.Parts;
using Cronos;

namespace BrickMind.ApiService.Tests.Infrastructure.Parts;

public class PartsCatalogImportServiceTests
{
    private static readonly CronExpression Daily4Am = CronExpression.Parse("0 4 * * *");

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void NextRun_AfterSuccess_IsTheNextScheduledOccurrence()
    {
        var next = PartsCatalogImportService.NextRun(Daily4Am, TimeZoneInfo.Utc, Now, retryAfter: null);

        Assert.That(next, Is.EqualTo(new DateTimeOffset(2026, 12, 11, 4, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void NextRun_AfterFailure_RetriesBeforeTheNextOccurrence()
    {
        var next = PartsCatalogImportService.NextRun(Daily4Am, TimeZoneInfo.Utc, Now, TimeSpan.FromHours(1));

        Assert.That(next, Is.EqualTo(Now.AddHours(1)));
    }

    [Test]
    public void NextRun_AfterFailure_DoesNotPostponeAnEarlierOccurrence()
    {
        var hourly = CronExpression.Parse("0 * * * *");

        var next = PartsCatalogImportService.NextRun(hourly, TimeZoneInfo.Utc, Now.AddMinutes(30), TimeSpan.FromHours(2));

        Assert.That(next, Is.EqualTo(Now.AddHours(1)));
    }

    [Test]
    public void NextRun_UsesTheConfiguredTimeZone()
    {
        var rome = TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome");

        var next = PartsCatalogImportService.NextRun(Daily4Am, rome, Now, retryAfter: null);

        // 4:00 a Roma d'inverno (UTC+1) sono le 3:00 UTC.
        Assert.That(next.UtcDateTime, Is.EqualTo(new DateTime(2026, 12, 11, 3, 0, 0, DateTimeKind.Utc)));
    }

    [TestCase("0 4 * * *", null, true)]
    [TestCase("*/30 * * * *", "Europe/Rome", true)]
    [TestCase("ogni notte", null, false)]
    [TestCase("0 4 * * * *", null, false)]
    [TestCase("0 4 * * *", "Marte/Olympus", false)]
    public void TryParseSchedule_ValidatesExpressionAndTimeZone(string schedule, string? timeZone, bool valid)
    {
        var options = new PartsCatalogOptions { ImportSchedule = schedule, ImportTimeZone = timeZone };

        Assert.That(options.TryParseSchedule(out var error), Is.EqualTo(valid), error);
    }
}
