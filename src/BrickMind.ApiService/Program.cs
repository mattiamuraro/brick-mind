using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.ApiService.Shared;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// Service defaults di Aspire: OpenTelemetry, health check, service discovery, resilienza.
builder.AddServiceDefaults();

// Client integration Aspire per SQL Server + EF Core: connection string iniettata dall'AppHost,
// retry, health check e tracing configurati automaticamente.
// Lo schema è gestito dal BrickMind.MigrationService: l'API parte solo a migration completate.
builder.AddSqlServerDbContext<AppDbContext>(AppDbContext.ResourceName);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddCookieIdentity();
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddSetCatalog(builder.Configuration);
// Catalogo di tutti i pezzi (in produzione e ritirati), aggiornato da un servizio in background.
builder.Services.AddPartsCatalog(builder.Configuration);
builder.Services.AddSetRecognition(builder.Configuration);
builder.Services.AddPlayground(builder.Configuration);
builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(
    RecognitionServiceCollectionExtensions.TelemetrySourceName,
    PlaygroundServiceCollectionExtensions.TelemetrySourceName));
builder.Services.AddFeatures(typeof(Program).Assembly);

var app = builder.Build();

// Indirizzo reale del client dietro al proxy del frontend (serve ai limiti per IP).
app.UseForwardedHeaders();
app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    // Solo sulle risposte HTTPS (anche dietro al proxy, grazie a X-Forwarded-Proto).
    app.UseHsts();
}

app.UseAuthentication();
app.UseAuthorization();
// Dopo l'autenticazione: i limiti degli endpoint autenticati sono per utente.
app.UseRateLimiter();

app.MapFeatureEndpoints();
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
