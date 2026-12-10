namespace BrickMind.ApiService.Shared;

public enum ErrorType
{
    Failure = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    Unauthorized = 4,
    Forbidden = 5,
    Unavailable = 6,
    TooManyRequests = 7
}

/// <summary>
/// Errore di dominio/applicativo restituito tramite <see cref="Result"/> invece di lanciare eccezioni.
/// </summary>
public sealed record Error(string Code, string Description, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);

    /// <summary>Errori di validazione per campo (nome proprietà → messaggi).</summary>
    public IReadOnlyDictionary<string, string[]> ValidationErrors { get; init; } =
        new Dictionary<string, string[]>();

    public static Error Failure(string code, string description) => new(code, description, ErrorType.Failure);

    public static Error NotFound(string code, string description) => new(code, description, ErrorType.NotFound);

    public static Error Conflict(string code, string description) => new(code, description, ErrorType.Conflict);

    public static Error Unauthorized(string code, string description) => new(code, description, ErrorType.Unauthorized);

    public static Error Forbidden(string code, string description) => new(code, description, ErrorType.Forbidden);

    /// <summary>Dipendenza esterna non raggiungibile (es. catalogo dei set).</summary>
    public static Error Unavailable(string code, string description) => new(code, description, ErrorType.Unavailable);

    /// <summary>L'utente ha superato un limite d'uso (es. troppi lavori del portale in corso).</summary>
    public static Error TooManyRequests(string code, string description) => new(code, description, ErrorType.TooManyRequests);

    public static Error Validation(IReadOnlyDictionary<string, string[]> errors) =>
        new("General.Validation", "Si sono verificati uno o più errori di validazione.", ErrorType.Validation)
        {
            ValidationErrors = errors
        };

    public static Error Validation(IEnumerable<FluentValidation.Results.ValidationFailure> failures) =>
        Validation(failures
            .GroupBy(f => f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray()));
}
