namespace BrickMind.ApiService.Shared;

public static class ResultExtensions
{
    /// <summary>Risposta dell'endpoint: <paramref name="onSuccess"/> se il risultato è positivo, altrimenti ProblemDetails.</summary>
    public static IResult ToHttpResult(this Result result, Func<IResult> onSuccess) =>
        result.IsSuccess ? onSuccess() : result.ToProblemDetails();

    /// <summary>Risposta dell'endpoint: <paramref name="onSuccess"/> con il valore, altrimenti ProblemDetails.</summary>
    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : result.ToProblemDetails();

    /// <summary>
    /// Converte un <see cref="Result"/> fallito in una risposta RFC 7807 (ProblemDetails).
    /// </summary>
    public static IResult ToProblemDetails(this Result result)
    {
        if (result.IsSuccess)
        {
            throw new InvalidOperationException("Impossibile convertire un risultato di successo in ProblemDetails.");
        }

        var error = result.Error;

        if (error.Type == ErrorType.Validation)
        {
            return Results.ValidationProblem(
                errors: error.ValidationErrors.ToDictionary(),
                title: "Richiesta non valida",
                detail: error.Description,
                extensions: new Dictionary<string, object?> { ["code"] = error.Code });
        }

        var (statusCode, title) = error.Type switch
        {
            ErrorType.NotFound => (StatusCodes.Status404NotFound, "Risorsa non trovata"),
            ErrorType.Conflict => (StatusCodes.Status409Conflict, "Conflitto"),
            ErrorType.Unauthorized => (StatusCodes.Status401Unauthorized, "Non autenticato"),
            ErrorType.Forbidden => (StatusCodes.Status403Forbidden, "Accesso negato"),
            ErrorType.Unavailable => (StatusCodes.Status503ServiceUnavailable, "Servizio non disponibile"),
            ErrorType.TooManyRequests => (StatusCodes.Status429TooManyRequests, "Troppe richieste"),
            _ => (StatusCodes.Status500InternalServerError, "Errore interno")
        };

        return Results.Problem(
            statusCode: statusCode,
            title: title,
            detail: error.Description,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
    }
}
