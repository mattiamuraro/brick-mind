using BrickMind.ApiService.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace BrickMind.ApiService.Tests.Shared;

public class ResultExtensionsTests
{
    [TestCase(ErrorType.NotFound, StatusCodes.Status404NotFound)]
    [TestCase(ErrorType.Conflict, StatusCodes.Status409Conflict)]
    [TestCase(ErrorType.Unauthorized, StatusCodes.Status401Unauthorized)]
    [TestCase(ErrorType.Forbidden, StatusCodes.Status403Forbidden)]
    [TestCase(ErrorType.Unavailable, StatusCodes.Status503ServiceUnavailable)]
    [TestCase(ErrorType.TooManyRequests, StatusCodes.Status429TooManyRequests)]
    [TestCase(ErrorType.Failure, StatusCodes.Status500InternalServerError)]
    public void ToProblemDetails_MapsErrorTypeToStatusCode(ErrorType type, int expectedStatus)
    {
        var error = new Error("Code.X", "Dettaglio", type);

        var problem = Result.Failure(error).ToProblemDetails() as ProblemHttpResult;

        Assert.That(problem, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(problem!.StatusCode, Is.EqualTo(expectedStatus));
            Assert.That(problem.ProblemDetails.Detail, Is.EqualTo("Dettaglio"));
            Assert.That(problem.ProblemDetails.Extensions["code"], Is.EqualTo("Code.X"));
        });
    }

    [Test]
    public void ToProblemDetails_ValidationError_ReturnsValidationProblemWithFieldErrors()
    {
        var error = Error.Validation(new Dictionary<string, string[]>
        {
            ["Email"] = ["Email non valida"]
        });

        var problem = Result.Failure(error).ToProblemDetails() as ProblemHttpResult;

        Assert.That(problem, Is.Not.Null);
        var details = problem!.ProblemDetails as HttpValidationProblemDetails;
        Assert.That(details, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(problem.StatusCode, Is.EqualTo(StatusCodes.Status400BadRequest));
            Assert.That(details!.Errors["Email"], Is.EqualTo(new[] { "Email non valida" }));
            Assert.That(details.Extensions["code"], Is.EqualTo("General.Validation"));
        });
    }

    [Test]
    public void ToProblemDetails_OnSuccess_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Result.Success().ToProblemDetails());
    }

    [Test]
    public void ToHttpResult_OnSuccess_UsesTheSuccessResult()
    {
        var http = Result.Success().ToHttpResult(Results.NoContent);

        Assert.That(http, Is.TypeOf<NoContent>());
    }

    [Test]
    public void ToHttpResult_WithValue_PassesTheValueToTheSuccessResult()
    {
        var http = Result.Success(42).ToHttpResult(value => Results.Ok(value)) as Ok<int>;

        Assert.That(http?.Value, Is.EqualTo(42));
    }

    [Test]
    public void ToHttpResult_OnFailure_ReturnsProblemDetailsWithoutCallingTheSuccessResult()
    {
        var called = false;

        var http = Result.Failure<int>(Error.NotFound("Code.X", "Assente"))
            .ToHttpResult(value => { called = true; return Results.Ok(value); }) as ProblemHttpResult;

        Assert.Multiple(() =>
        {
            Assert.That(called, Is.False);
            Assert.That(http?.StatusCode, Is.EqualTo(StatusCodes.Status404NotFound));
        });
    }
}
