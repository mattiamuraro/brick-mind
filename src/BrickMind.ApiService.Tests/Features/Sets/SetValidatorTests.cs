using BrickMind.ApiService.Features.Sets;

namespace BrickMind.ApiService.Tests.Features.Sets;

public class ListUserSetsValidatorTests
{
    private readonly ListUserSets.Validator _validator = new();

    [Test]
    public void EmptyFilter_Passes()
    {
        Assert.That(_validator.Validate(new ListUserSets.Filter()).IsValid, Is.True);
    }

    [Test]
    public void FullFilter_Passes()
    {
        var filter = new ListUserSets.Filter("75192", "Falcon", 100, 8000, true, "-parts", 2, 50);

        Assert.That(_validator.Validate(filter).IsValid, Is.True);
    }

    [Test]
    public void MaxPartsLowerThanMinParts_Fails()
    {
        var result = _validator.Validate(new ListUserSets.Filter(MinParts: 500, MaxParts: 100));

        Assert.That(result.Errors.Select(e => e.PropertyName), Does.Contain(nameof(ListUserSets.Filter.MaxParts)));
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(100, true)]
    [TestCase(101, false)]
    public void PageSize_Boundaries(int pageSize, bool expectedValid)
    {
        Assert.That(_validator.Validate(new ListUserSets.Filter(PageSize: pageSize)).IsValid, Is.EqualTo(expectedValid));
    }

    [TestCase("name", true)]
    [TestCase("-added", true)]
    [TestCase("price", false)]
    public void Sort_OnlyKnownValues(string sort, bool expectedValid)
    {
        Assert.That(_validator.Validate(new ListUserSets.Filter(Sort: sort)).IsValid, Is.EqualTo(expectedValid));
    }

    [Test]
    public void NegativeMinParts_Fails()
    {
        Assert.That(_validator.Validate(new ListUserSets.Filter(MinParts: -1)).IsValid, Is.False);
    }
}

public class CreateUserSetValidatorTests
{
    private readonly CreateUserSet.Validator _validator = new();

    [TestCase("75192", true)]
    [TestCase("75192-1", true)]
    [TestCase("", false)]
    [TestCase("75 192", false)]
    public void SetNumber_Format(string setNumber, bool expectedValid)
    {
        Assert.That(_validator.Validate(new CreateUserSet.Command(setNumber)).IsValid, Is.EqualTo(expectedValid));
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(999, true)]
    [TestCase(1000, false)]
    public void Quantity_Boundaries(int quantity, bool expectedValid)
    {
        Assert.That(_validator.Validate(new CreateUserSet.Command("75192", quantity)).IsValid, Is.EqualTo(expectedValid));
    }

    [TestCase(2000, true)]
    [TestCase(2001, false)]
    public void Notes_MaxLength(int length, bool expectedValid)
    {
        var command = new CreateUserSet.Command("75192", 1, new string('x', length));

        Assert.That(_validator.Validate(command).IsValid, Is.EqualTo(expectedValid));
    }
}
