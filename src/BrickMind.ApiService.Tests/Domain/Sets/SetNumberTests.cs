using BrickMind.ApiService.Domain.Sets;

namespace BrickMind.ApiService.Tests.Domain.Sets;

public class SetNumberTests
{
    [TestCase("75192", "75192-1")]
    [TestCase(" 75192-1 ", "75192-1")]
    [TestCase("10294-2", "10294-2")]
    [TestCase("fig-000001", "fig-000001")]
    [TestCase("SW0001A", "sw0001a-1")]
    public void TryNormalize_ValidInput_ReturnsCatalogFormat(string input, string expected)
    {
        Assert.Multiple(() =>
        {
            Assert.That(SetNumber.TryNormalize(input, out var setNumber), Is.True);
            Assert.That(setNumber, Is.EqualTo(expected));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("75192 1")]
    [TestCase("75192--1")]
    [TestCase("-1")]
    [TestCase("75192/1")]
    [TestCase("123456789012345678901")]
    public void TryNormalize_InvalidInput_ReturnsFalse(string? input)
    {
        Assert.That(SetNumber.TryNormalize(input, out _), Is.False);
    }
}
