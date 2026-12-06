using BrickMind.ApiService.Features.Auth;

namespace BrickMind.ApiService.Tests.Features.Auth;

public class RegisterValidatorTests
{
    private readonly Register.Validator _validator = new();

    private static Register.Command Valid() => new("mario@example.com", "Password123", "Mario");

    [Test]
    public void ValidCommand_Passes()
    {
        Assert.That(_validator.Validate(Valid()).IsValid, Is.True);
    }

    [TestCase("")]
    [TestCase("non-una-email")]
    public void InvalidEmail_Fails(string email)
    {
        var result = _validator.Validate(Valid() with { Email = email });

        Assert.That(result.Errors.Select(e => e.PropertyName), Does.Contain(nameof(Register.Command.Email)));
    }

    [Test]
    public void EmptyDisplayName_Fails()
    {
        var result = _validator.Validate(Valid() with { DisplayName = "" });

        Assert.That(result.Errors.Select(e => e.PropertyName), Does.Contain(nameof(Register.Command.DisplayName)));
    }

    [TestCase(100, true)]
    [TestCase(101, false)]
    public void DisplayName_MaxLengthBoundary(int length, bool expectedValid)
    {
        var result = _validator.Validate(Valid() with { DisplayName = new string('x', length) });

        Assert.That(result.IsValid, Is.EqualTo(expectedValid));
    }

    [TestCase(7, false)]
    [TestCase(8, true)]
    public void Password_MinLengthBoundary(int length, bool expectedValid)
    {
        var result = _validator.Validate(Valid() with { Password = new string('a', length) });

        Assert.That(result.IsValid, Is.EqualTo(expectedValid));
    }
}
