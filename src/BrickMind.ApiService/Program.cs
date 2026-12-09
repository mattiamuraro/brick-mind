using BrickMind.ApiService.Infrastructure.Catalog;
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
builder.Services.AddSetCatalog(builder.Configuration);
builder.Services.AddSetRecognition(builder.Configuration);
builder.Services.AddPlayground(builder.Configuration);
builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(
    RecognitionServiceCollectionExtensions.TelemetrySourceName,
    PlaygroundServiceCollectionExtensions.TelemetrySourceName));
builder.Services.AddFeatures(typeof(Program).Assembly);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapFeatureEndpoints();
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
