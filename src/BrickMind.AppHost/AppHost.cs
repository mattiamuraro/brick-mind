var builder = DistributedApplication.CreateBuilder(args);

// SQL Server in container con volume dati persistente: il database sopravvive ai riavvii
// dell'AppHost e il container non viene ricreato a ogni esecuzione.
// La password di "sa" è generata da Aspire e salvata negli user secrets dell'AppHost.
var sql = builder.AddSqlServer("sql")
    .WithDataVolume("brickmind-sql-data")
    .WithLifetime(ContainerLifetime.Persistent);

var database = sql.AddDatabase("brickminddb");

// Worker che applica le migration EF Core e termina. Per riapplicarle basta
// riavviare la risorsa "migrations" dalla dashboard di Aspire.
var migrations = builder.AddDotnetProject("migrations", "../BrickMind.MigrationService/BrickMind.MigrationService.csproj")
    .WithReference(database)
    .WaitFor(database);

// Catalogo dei set. Di default: Rebrickable (dati e pezzi) + Brickset (disponibilità, opzionale).
// Chiavi da impostare negli user secrets dell'AppHost:
//   dotnet user-secrets set "Parameters:rebrickable-api-key" "<chiave>"   (obbligatoria)
//   dotnet user-secrets set "Parameters:brickset-api-key" "<chiave>"      (opzionale)
// Se manca, la chiave Rebrickable viene richiesta dalla dashboard di Aspire.
// Con "Catalog:Provider" = "Sample" si usa un piccolo catalogo fittizio, senza chiavi.
var catalogProvider = builder.Configuration["Catalog:Provider"];
var useSampleCatalog = string.Equals(catalogProvider, "Sample", StringComparison.OrdinalIgnoreCase);

// API backend (.NET Minimal API, Vertical Slice Architecture).
// Parte solo dopo che le migration sono state applicate con successo.
var api = builder.AddDotnetProject("apiservice", "../BrickMind.ApiService/BrickMind.ApiService.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(database)
    .WaitFor(database)
    .WaitForCompletion(migrations);

if (useSampleCatalog)
{
    api.WithEnvironment("Catalog__Provider", "Sample");
}
else
{
    api.WithEnvironment("Catalog__RebrickableApiKey", builder.AddParameter("rebrickable-api-key", secret: true));

    if (!string.IsNullOrWhiteSpace(builder.Configuration["Parameters:brickset-api-key"]))
    {
        api.WithEnvironment("Catalog__BricksetApiKey", builder.AddParameter("brickset-api-key", secret: true));
    }
}

// Frontend Angular: il dev server inoltra /api all'apiservice (vedi proxy.conf.js),
// quindi browser e API condividono la stessa origine e il cookie di autenticazione.
// In publish viene servito come sito statico tramite YARP, con /api inoltrato all'API.
builder.AddJavaScriptApp("web", "../BrickMind.Web", runScriptName: "start")
    .WithHttpEndpoint(env: "PORT")
    .WithExternalHttpEndpoints()
    .WithReference(api)
    .WaitFor(api)
    .PublishAsStaticWebsite("/api", api, options => options.OutputPath = "dist/brickmind-web/browser");

builder.Build().Run();
