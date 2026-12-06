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

// Riconoscimento dei set da foto tramite un modello vision. "Recognition:Provider" (config AppHost):
//   Ollama (default)  modello locale in un container dedicato, scaricato una volta nel volume dati.
//                     "Recognition:Model" sceglie il modello, "Recognition:UseGpu"=false lo esegue su CPU,
//                     "Recognition:KeepAlive" quanto resta in memoria dopo l'ultimo uso (default 30m).
//   OpenAI            qualunque servizio compatibile OpenAI; connection string negli user secrets dell'AppHost:
//                     dotnet user-secrets set "ConnectionStrings:vision" "Endpoint=https://api.openai.com/v1;Model=<modello>;Key=<chiave>"
//   Sample            riconoscitore fittizio (test e sviluppo offline)    Disabled  funzione spenta
var recognitionProvider = builder.Configuration["Recognition:Provider"] ?? "Ollama";
api.WithEnvironment("Recognition__Provider", recognitionProvider);

if (string.Equals(recognitionProvider, "Ollama", StringComparison.OrdinalIgnoreCase))
{
    var ollama = builder.AddOllama("ollama")
        .WithImageTag("0.40.21")
        .WithDataVolume("brickmind-ollama-data")
        .WithLifetime(ContainerLifetime.Persistent)
        // Tiene il modello in memoria tra una foto e l'altra: ricaricarlo richiede da secondi a minuti.
        .WithEnvironment("OLLAMA_KEEP_ALIVE", builder.Configuration["Recognition:KeepAlive"] ?? "30m");

    if (!string.Equals(builder.Configuration["Recognition:UseGpu"], "false", StringComparison.OrdinalIgnoreCase))
    {
        ollama.WithGPUSupport();
    }

    // Niente WaitFor: al primo avvio il download del modello (~3 GB) richiede alcuni minuti
    // e il resto dell'app deve restare utilizzabile nel frattempo.
    var vision = ollama.AddModel("vision", builder.Configuration["Recognition:Model"] ?? "qwen3-vl:4b-instruct");
    // L'API carica il modello all'avvio (in background), così la prima foto non attende.
    api.WithReference(vision)
        .WithEnvironment("Recognition__WarmUp", "true");
}
else if (string.Equals(recognitionProvider, "OpenAI", StringComparison.OrdinalIgnoreCase))
{
    api.WithReference(builder.AddConnectionString("vision"));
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
