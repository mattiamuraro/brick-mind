using BrickMind.ApiService.Domain.Users;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace BrickMind.ApiService.Shared;

public static class AuthenticationExtensions
{
    public const string AuthCookieName = "brickmind.auth";

    /// <summary>Isola le chiavi di Data Protection: le istanze con lo stesso nome condividono i cookie.</summary>
    public const string DataProtectionApplicationName = "BrickMind";

    /// <summary>
    /// ASP.NET Core Identity con cookie HttpOnly. La SPA Angular chiama l'API tramite
    /// il proxy di sviluppo (stessa origine), quindi non servono token in JavaScript.
    /// </summary>
    public static IServiceCollection AddCookieIdentity(this IServiceCollection services)
    {
        // Le chiavi che cifrano il cookie stanno nel database: senza, a ogni riavvio del container
        // (o su un'altra istanza dell'API) i cookie esistenti non sarebbero più validi.
        services
            .AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName)
            .PersistKeysToDbContext<AppDbContext>();

        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = AuthCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;

            // API: niente redirect verso pagine di login, solo status code.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddAuthorization();

        services
            .AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();

        return services;
    }
}
