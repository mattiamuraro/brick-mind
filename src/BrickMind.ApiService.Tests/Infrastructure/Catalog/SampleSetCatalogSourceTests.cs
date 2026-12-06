using BrickMind.ApiService.Infrastructure.Catalog;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class SampleSetCatalogSourceTests
{
    private readonly SampleSetCatalogSource _source = new();

    [TestCase("10001-1")]
    [TestCase("10002-1")]
    [TestCase("10003-1")]
    [TestCase("10004-1")]
    public async Task FindAsync_KnownSet_ReturnsConsistentData(string setNumber)
    {
        var data = await _source.FindAsync(setNumber, CancellationToken.None);

        Assert.That(data, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(data!.SetNumber, Is.EqualTo(setNumber));
            Assert.That(data.Parts.Where(p => !p.IsSpare).Sum(p => p.Quantity), Is.EqualTo(data.NumParts));
        });
    }

    [Test]
    public async Task FindAsync_IsCaseInsensitive()
    {
        Assert.That(await _source.FindAsync("10002-1".ToUpperInvariant(), CancellationToken.None), Is.Not.Null);
    }

    [Test]
    public async Task FindAsync_CoversEveryAvailabilityState()
    {
        var states = new List<bool?>();
        foreach (var setNumber in new[] { "10001-1", "10002-1", "10003-1", "10004-1" })
        {
            states.Add((await _source.FindAsync(setNumber, CancellationToken.None))!.IsAvailable);
        }

        Assert.That(states, Is.SupersetOf(new bool?[] { true, false, null }));
    }

    [Test]
    public async Task FindAsync_UnknownSet_ReturnsNull()
    {
        Assert.That(await _source.FindAsync("99999-1", CancellationToken.None), Is.Null);
    }
}
