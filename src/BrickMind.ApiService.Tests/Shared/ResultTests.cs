using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Tests.Shared;

public class ResultTests
{
    private static readonly Error SampleError = Error.NotFound("Sample.NotFound", "Non trovato");

    [Test]
    public void Success_HasNoError()
    {
        var result = Result.Success();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.IsFailure, Is.False);
            Assert.That(result.Error, Is.EqualTo(Error.None));
        });
    }

    [Test]
    public void Failure_CarriesError()
    {
        var result = Result.Failure(SampleError);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.SameAs(SampleError));
        });
    }

    [Test]
    public void Failure_WithNoneError_Throws()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Error.None));
    }

    [Test]
    public void GenericSuccess_ExposesValue()
    {
        var result = Result.Success(42);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(42));
        });
    }

    [Test]
    public void GenericFailure_AccessingValue_Throws()
    {
        var result = Result.Failure<int>(SampleError);

        Assert.Throws<InvalidOperationException>(() => _ = result.Value);
    }

    [Test]
    public void ImplicitConversion_FromValue_IsSuccess()
    {
        Result<string> result = "ciao";

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo("ciao"));
        });
    }

    [Test]
    public void ImplicitConversion_FromError_IsFailure()
    {
        Result<string> result = SampleError;

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.SameAs(SampleError));
        });
    }
}
