namespace BrickMind.ApiService.Shared;

/// <summary>
/// Intestazioni di sicurezza su tutte le risposte dell'API. Le risposte sono JSON o immagini SVG generate
/// dal motore: nessuna deve essere interpretata come pagina. La CSP con <c>sandbox</c> rende inerte un SVG
/// aperto direttamente nel browser (niente script né accesso all'origine, anche se un giorno il renderer
/// lasciasse passare del markup); <c>style-src 'unsafe-inline'</c> lascia gli attributi di stile dei disegni.
/// </summary>
public static class SecurityHeaders
{
    internal const string ContentSecurityPolicy =
        "default-src 'none'; style-src 'unsafe-inline'; img-src data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; sandbox";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
                headers["Referrer-Policy"] = "no-referrer";
                headers["Cross-Origin-Resource-Policy"] = "same-origin";
                return Task.CompletedTask;
            });

            await next(context);
        });
}
