using BrickMind.ApiService.Shared;
using FluentValidation.Results;

namespace BrickMind.ApiService.Tests.Shared;

public class ErrorTests
{
    [TestCase(ErrorType.NotFound)]
    [TestCase(ErrorType.Conflict)]
    [TestCase(ErrorType.Unauthorized)]
    [TestCase(ErrorType.Forbidden)]
    [TestCase(ErrorType.Unavailable)]
    [TestCase(ErrorType.Failure)]
    public void Factories_SetTypeCodeAndDescription(ErrorType type)
    {
        Func<string, string, Error> factory = type switch
        {
            ErrorType.NotFound => Error.NotFound,
            ErrorType.Conflict => Error.Conflict,
            ErrorType.Unauthorized => Error.Unauthorized,
            ErrorType.Forbidden => Error.Forbidden,
            ErrorType.Unavailable => Error.Unavailable,
            _ => Error.Failure
        };

        var error = factory("Code.X", "Descrizione");

        Assert.Multiple(() =>
        {
            Assert.That(error.Type, Is.EqualTo(type));
            Assert.That(error.Code, Is.EqualTo("Code.X"));
            Assert.That(error.Description, Is.EqualTo("Descrizione"));
            Assert.That(error.ValidationErrors, Is.Empty);
        });
    }

    [Test]
    public void Validation_FromFailures_GroupsByPropertyAndRemovesDuplicates()
    {
        ValidationFailure[] failures =
        [
            new("Email", "Email obbligatoria"),
            new("Email", "Email non valida"),
            new("Email", "Email obbligatoria"),
            new("Password", "Password troppo corta")
        ];

        var error = Error.Validation(failures);

        Assert.Multiple(() =>
        {
            Assert.That(error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(error.Code, Is.EqualTo("General.Validation"));
            Assert.That(error.ValidationErrors.Keys, Is.EquivalentTo(new[] { "Email", "Password" }));
            Assert.That(error.ValidationErrors["Email"], Is.EqualTo(new[] { "Email obbligatoria", "Email non valida" }));
            Assert.That(error.ValidationErrors["Password"], Is.EqualTo(new[] { "Password troppo corta" }));
        });
    }
}
