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

// Limiti d'uso dell'API (rate limiting per IP/utente e lavori del Playground in corso per utente):
// attivi di default; "RateLimiting:Enabled"=false e "Playground:MaxActiveJobsPerUser"=0 li spengono
// (li usano i test di integrazione, che registrano molti utenti dallo stesso indirizzo).
if (builder.Configuration["RateLimiting:Enabled"] is { Length: > 0 } rateLimiting)
{
    api.WithEnvironment("RateLimiting__Enabled", rateLimiting);
}

if (builder.Configuration["Playground:MaxActiveJobsPerUser"] is { Length: > 0 } maxActiveJobs)
{
    api.WithEnvironment("Playground__MaxActiveJobsPerUser", maxActiveJobs);
}

// Catalogo dei pezzi: importato sempre all'avvio e poi secondo "PartsCatalog:ImportSchedule" (cron a 5 campi,
// default "0 4 * * *") nel fuso "PartsCatalog:ImportTimeZone" (es. "Europe/Rome", default quello del server).
// "PartsCatalog:PhysicalDataDailyLimit" = pezzi di cui leggere peso e misure da BrickLink ogni giorno (0 = mai).
foreach (var setting in new[] { "ImportEnabled", "ImportSchedule", "ImportTimeZone", "PhysicalDataDailyLimit" })
{
    if (builder.Configuration[$"PartsCatalog:{setting}"] is { Length: > 0 } value)
    {
        api.WithEnvironment($"PartsCatalog__{setting}", value);
    }
}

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

    // Prezzi del mercato dei collezionisti (BrickLink, opzionale): credenziali OAuth dell'access token
    // creato su https://www.bricklink.com/v2/api/register_consumer.page, negli user secrets dell'AppHost:
    //   dotnet user-secrets set "Parameters:bricklink-consumer-key" "<consumer key>"
    //   dotnet user-secrets set "Parameters:bricklink-consumer-secret" "<consumer secret>"
    //   dotnet user-secrets set "Parameters:bricklink-token-value" "<token value>"
    //   dotnet user-secrets set "Parameters:bricklink-token-secret" "<token secret>"
    if (!string.IsNullOrWhiteSpace(builder.Configuration["Parameters:bricklink-consumer-key"]))
    {
        api.WithEnvironment("Catalog__BrickLink__ConsumerKey", builder.AddParameter("bricklink-consumer-key", secret: true))
            .WithEnvironment("Catalog__BrickLink__ConsumerSecret", builder.AddParameter("bricklink-consumer-secret", secret: true))
            .WithEnvironment("Catalog__BrickLink__TokenValue", builder.AddParameter("bricklink-token-value", secret: true))
            .WithEnvironment("Catalog__BrickLink__TokenSecret", builder.AddParameter("bricklink-token-secret", secret: true));
    }
}

// Modelli linguistici locali (Ollama): un solo container condiviso da riconoscimento e Playground,
// creato solo se almeno una delle due funzioni lo usa. Impostazioni del container (config AppHost):
//   "Recognition:UseGpu"=false lo esegue su CPU, "Recognition:KeepAlive" quanto un modello resta
//   in memoria dopo l'ultimo uso (default 30m).
IResourceBuilder<OllamaResource>? ollama = null;

IResourceBuilder<OllamaResource> GetOllama()
{
    if (ollama is not null)
    {
        return ollama;
    }

    ollama = builder.AddOllama("ollama")
        .WithImageTag("0.40.21")
        .WithDataVolume("brickmind-ollama-data")
        .WithLifetime(ContainerLifetime.Persistent)
        // Tiene il modello in memoria tra una richiesta e l'altra: ricaricarlo richiede da secondi a minuti.
        .WithEnvironment("OLLAMA_KEEP_ALIVE", builder.Configuration["Recognition:KeepAlive"] ?? "30m")
        // Contesto dei modelli: il predefinito (4096 token) non basta per le istruzioni del Playground, la
        // conversazione e la risposta JSON; oltre il limite llama.cpp scarta metà del contesto e il modello
        // perde le istruzioni (risposte senza senso o generazione senza fine).
        .WithEnvironment("OLLAMA_CONTEXT_LENGTH", builder.Configuration["Ollama:ContextLength"] ?? "16384");

    if (!string.Equals(builder.Configuration["Recognition:UseGpu"], "false", StringComparison.OrdinalIgnoreCase))
    {
        ollama.WithGPUSupport();
    }

    return ollama;
}

// Riconoscimento dei set da foto tramite un modello vision. "Recognition:Provider" (config AppHost):
//   Ollama (default)  modello locale nel container Ollama, scaricato una volta nel volume dati.
//                     "Recognition:Model" sceglie il modello.
//   OpenAI            qualunque servizio compatibile OpenAI; connection string negli user secrets dell'AppHost:
//                     dotnet user-secrets set "ConnectionStrings:vision" "Endpoint=https://api.openai.com/v1;Model=<modello>;Key=<chiave>"
//   Sample            riconoscitore fittizio (test e sviluppo offline)    Disabled  funzione spenta
var recognitionProvider = builder.Configuration["Recognition:Provider"] ?? "Ollama";
api.WithEnvironment("Recognition__Provider", recognitionProvider);

if (string.Equals(recognitionProvider, "Ollama", StringComparison.OrdinalIgnoreCase))
{
    // Niente WaitFor: al primo avvio il download del modello (~3 GB) richiede alcuni minuti
    // e il resto dell'app deve restare utilizzabile nel frattempo.
    var vision = GetOllama().AddModel("vision", builder.Configuration["Recognition:Model"] ?? "qwen3-vl:4b-instruct");
    // L'API carica il modello all'avvio (in background), così la prima foto non attende.
    api.WithReference(vision)
        .WithEnvironment("Recognition__WarmUp", "true");
}
else if (string.Equals(recognitionProvider, "OpenAI", StringComparison.OrdinalIgnoreCase))
{
    api.WithReference(builder.AddConnectionString("vision"));
}

// Playground: il modello testuale che progetta le costruzioni insieme all'utente. "Playground:Provider":
//   Ollama (default)  modello locale nel container Ollama; "Playground:Model" sceglie il modello.
//                     Per progetti di qualità conviene un modello grande (o un servizio cloud).
//   OpenAI            qualunque servizio compatibile OpenAI; connection string negli user secrets dell'AppHost:
//                     dotnet user-secrets set "ConnectionStrings:designer" "Endpoint=https://api.openai.com/v1;Model=<modello>;Key=<chiave>"
//   Sample            progettista fittizio (test e sviluppo offline)    Disabled  funzione spenta
var playgroundProvider = builder.Configuration["Playground:Provider"] ?? "Ollama";
api.WithEnvironment("Playground__Provider", playgroundProvider);

if (string.Equals(playgroundProvider, "Ollama", StringComparison.OrdinalIgnoreCase))
{
    // Anche qui niente WaitFor: il primo download non deve bloccare il resto dell'app.
    api.WithReference(GetOllama().AddModel("designer", builder.Configuration["Playground:Model"] ?? "qwen3:4b-instruct"));
}
else if (string.Equals(playgroundProvider, "OpenAI", StringComparison.OrdinalIgnoreCase))
{
    api.WithReference(builder.AddConnectionString("designer"));
}

// Motore di costruzione del Playground (Python + FastAPI, cartella BrickMind.BuildEngine): trasforma la forma
// progettata dal modello in mattoncini reali (solo combinazioni pezzo/colore esistenti, dal catalogo
// Rebrickable), verifica che ogni pezzo sia incastrato, calcola i passi, disegna le immagini ed esporta in LDraw.
// Aspire crea il virtual environment (.venv) e installa le dipendenze con pip al primo avvio (serve Python 3.12+).
if (!string.Equals(playgroundProvider, "Disabled", StringComparison.OrdinalIgnoreCase))
{
    var buildEngine = builder.AddUvicornApp("buildengine", "../BrickMind.BuildEngine", "brickengine.main:app")
        .WithPip()
        .WithHttpHealthCheck("/health");
    // Niente WaitFor: serve solo per generare i progetti e l'installazione iniziale non deve bloccare l'app.
    api.WithReference(buildEngine);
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
