using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace BrickMind.ApiService.Shared;

/// <summary>Nomi delle policy di rate limiting, da usare con <c>RequireRateLimiting</c>.</summary>
public static class RateLimitPolicies
{
    /// <summary>Accesso e registrazione: per indirizzo IP, contro i tentativi di indovinare le password.</summary>
    public const string Auth = "auth";

    /// <summary>Riconoscimento da foto: per utente, ogni richiesta occupa il modello vision.</summary>
    public const string Recognition = "recognition";

    /// <summary>Richieste di lavori al portale del Playground: per utente.</summary>
    public const string Playground = "playground";
}

/// <summary>Configurazione della sezione <c>RateLimiting</c>.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Spento solo nei test di integrazione, che registrano molti utenti dallo stesso indirizzo.</summary>
    public bool Enabled { get; set; } = true;

    public int AuthPermitLimit { get; set; } = 10;

    public TimeSpan AuthWindow { get; set; } = TimeSpan.FromMinutes(1);

    public int RecognitionPermitLimit { get; set; } = 10;

    public TimeSpan RecognitionWindow { get; set; } = TimeSpan.FromMinutes(1);

    public int PlaygroundPermitLimit { get; set; } = 20;

    public TimeSpan PlaygroundWindow { get; set; } = TimeSpan.FromMinutes(1);
}

public static class RateLimitingExtensions
{
    internal const string RejectedDetail =
        "Hai fatto troppe richieste in poco tempo. Attendi qualche istante e riprova.";

    /// <summary>
    /// Limiti per indirizzo IP (endpoint anonimi) e per utente (endpoint che usano i modelli locali).
    /// Il rifiuto è un 429 in formato ProblemDetails con l'intestazione <c>Retry-After</c>.
    /// </summary>
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>()
                      ?? new RateLimitingOptions();

        // In publish l'API è raggiungibile solo attraverso il proxy del frontend (YARP), che sostituisce
        // X-Forwarded-For con l'indirizzo reale del client: senza, tutti gli utenti avrebbero l'IP del proxy
        // e condividerebbero lo stesso limite. Si considera solo l'ultimo valore (quello scritto dal proxy).
        services.Configure<ForwardedHeadersOptions>(forwarded =>
        {
            forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            forwarded.ForwardLimit = 1;
            forwarded.KnownIPNetworks.Clear();
            forwarded.KnownProxies.Clear();
        });

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = WriteRejectionAsync;

            limiter.AddPolicy(RateLimitPolicies.Auth, context => options.Enabled
                ? FixedWindow($"ip:{ClientAddress(context)}", options.AuthPermitLimit, options.AuthWindow)
                : RateLimitPartition.GetNoLimiter("disabled"));

            limiter.AddPolicy(RateLimitPolicies.Recognition, context => options.Enabled
                ? FixedWindow(UserPartition(context), options.RecognitionPermitLimit, options.RecognitionWindow)
                : RateLimitPartition.GetNoLimiter("disabled"));

            limiter.AddPolicy(RateLimitPolicies.Playground, context => options.Enabled
                ? FixedWindow(UserPartition(context), options.PlaygroundPermitLimit, options.PlaygroundWindow)
                : RateLimitPartition.GetNoLimiter("disabled"));
        });

        return services;
    }

    private static RateLimitPartition<string> FixedWindow(string key, int permitLimit, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, permitLimit),
            Window = window,
            QueueLimit = 0,
            AutoReplenishment = true
        });

    /// <summary>Utente autenticato; altrimenti (non dovrebbe capitare: gli endpoint lo richiedono) l'indirizzo IP.</summary>
    internal static string UserPartition(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            ? $"user:{userId}"
            : $"ip:{ClientAddress(context)}";

    internal static string ClientAddress(HttpContext context) =>
        (context.Connection.RemoteIpAddress ?? IPAddress.None).ToString();

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var response = context.HttpContext.Response;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context.HttpContext,
            ProblemDetails =
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Troppe richieste",
                Detail = RejectedDetail,
                Extensions = { ["code"] = "General.TooManyRequests" }
            }
        });
    }
}
