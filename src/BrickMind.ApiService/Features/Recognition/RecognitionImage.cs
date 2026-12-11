using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Features.Recognition;

/// <summary>Foto inviata per il riconoscimento (set o pezzi): lettura del form multipart e validazione.</summary>
public static class RecognitionImage
{
    public const long MaxImageBytes = 10 * 1024 * 1024;

    /// <summary>Limite del corpo della richiesta: la foto più il margine per l'involucro multipart.</summary>
    public const long MaxRequestBytes = MaxImageBytes + 64 * 1024;

    /// <summary>Nome del campo del form con la foto.</summary>
    public const string FieldName = "image";

    public static readonly IReadOnlySet<string> AllowedMediaTypes =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    public sealed record Upload(ReadOnlyMemory<byte> Image, string MediaType);

    public static Error Invalid(string message) =>
        Error.Validation(new Dictionary<string, string[]> { [FieldName] = [message] });

    private static Error TooLarge => Invalid("La foto supera i 10 MB.");

    /// <returns>L'errore di validazione, oppure <c>null</c> se la foto è accettabile.</returns>
    public static Error? Validate(ReadOnlyMemory<byte> image, string mediaType)
    {
        if (image.IsEmpty)
        {
            return Invalid("Seleziona o scatta una foto.");
        }

        if (image.Length > MaxImageBytes)
        {
            return TooLarge;
        }

        return AllowedMediaTypes.Contains(mediaType)
            ? null
            : Invalid("Formato non supportato: usa JPEG, PNG o WebP.");
    }

    /// <summary>
    /// Legge la foto dal form. Il form viene letto qui e non tramite binding di IFormFile: un corpo oltre il limite
    /// fa fallire la lettura con un'eccezione, che il binding trasformerebbe in un 500. Senza foto restituisce un
    /// upload vuoto, rifiutato poi da <see cref="Validate"/>.
    /// </summary>
    public static async Task<Result<Upload>> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > MaxRequestBytes)
        {
            return TooLarge;
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            // Limite del corpo multipart superato (es. upload senza Content-Length).
            return TooLarge;
        }

        var file = form.Files.GetFile(FieldName);
        if (file is null)
        {
            return new Upload(ReadOnlyMemory<byte>.Empty, string.Empty);
        }

        // Controllo anticipato sulla dimensione per non caricare in memoria file enormi.
        if (file.Length > MaxImageBytes)
        {
            return TooLarge;
        }

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return new Upload(buffer.ToArray(), file.ContentType ?? string.Empty);
    }

    /// <summary>Opzioni comuni degli endpoint che ricevono una foto.</summary>
    public static RouteHandlerBuilder AcceptsRecognitionImage(this RouteHandlerBuilder builder) =>
        builder
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitPolicies.Recognition)
            // Upload multipart da una SPA sulla stessa origine: il cookie di autenticazione è
            // SameSite=Strict, quindi una richiesta cross-site non risulterebbe autenticata.
            .DisableAntiforgery()
            .WithFormOptions(multipartBodyLengthLimit: MaxRequestBytes)
            .Accepts<IFormFile>("multipart/form-data")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
}
