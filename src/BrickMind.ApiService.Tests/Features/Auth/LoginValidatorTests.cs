using BrickMind.ApiService.Features.Auth;

namespace BrickMind.ApiService.Tests.Features.Auth;

public class LoginValidatorTests
{
    private readonly Login.Validator _validator = new();

    [Test]
    public void ValidCommand_Passes()
    {
        var result = _validator.Validate(new Login.Command("mario@example.com", "qualsiasi"));

        Assert.That(result.IsValid, Is.True);
    }

    [TestCase("")]
    [TestCase("non-una-email")]
    public void InvalidEmail_Fails(string email)
    {
        var result = _validator.Validate(new Login.Command(email, "qualsiasi"));

        Assert.That(result.Errors.Select(e => e.PropertyName), Does.Contain(nameof(Login.Command.Email)));
    }

    [Test]
    public void EmptyPassword_Fails()
    {
        var result = _validator.Validate(new Login.Command("mario@example.com", ""));

        Assert.That(result.Errors.Select(e => e.PropertyName), Does.Contain(nameof(Login.Command.Password)));
    }
}
