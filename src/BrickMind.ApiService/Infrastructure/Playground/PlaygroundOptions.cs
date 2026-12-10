namespace BrickMind.ApiService.Infrastructure.Playground;

public enum PlaygroundProvider
{
    /// <summary>Playground non configurato: le richieste al portale rispondono 503.</summary>
    Disabled = 0,

    /// <summary>Modello testuale locale servito da Ollama (container gestito dall'AppHost).</summary>
    Ollama = 1,

    /// <summary>Qualunque servizio con API compatibile OpenAI (OpenAI, Azure OpenAI v1, OpenRouter, vLLM…).</summary>
    OpenAI = 2,

    /// <summary>Progettista fittizio deterministico: per test e sviluppo senza modello.</summary>
    Sample = 3
}

/// <summary>Configurazione della sezione <c>Playground</c>.</summary>
public sealed class PlaygroundOptions
{
    public const string SectionName = "Playground";

    /// <summary>
    /// Connection string del modello che progetta le costruzioni, nel formato
    /// <c>Endpoint=…;Model=…;Key=…</c> (la chiave è facoltativa con Ollama).
    /// </summary>
    public const string ConnectionStringName = "designer";

    public PlaygroundProvider Provider { get; set; } = PlaygroundProvider.Disabled;

    /// <summary>
    /// Tempo massimo per una risposta del modello: il progetto completo è una risposta lunga
    /// e con un modello locale può richiedere diversi minuti.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Tempo massimo di ogni richiesta al motore di costruzione (costruzione, anteprima o disegno).
    /// Allo scadere la richiesta non viene ripetuta.
    /// </summary>
    public TimeSpan BuildEngineTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Lavori del portale in attesa o in corso consentiti a ogni utente, su tutti i suoi progetti
    /// (0 = nessun limite): il modello locale esegue una richiesta alla volta e un solo utente
    /// non deve poter occupare la coda di tutti.
    /// </summary>
    public int MaxActiveJobsPerUser { get; set; } = 3;

    /// <summary>Memoria massima (MB) per le immagini SVG già disegnate dal motore (vedi PlaygroundImageCache).</summary>
    public int ImageCacheSizeMegabytes { get; set; } = 64;

    /// <summary>Messaggi più recenti della conversazione inviati al modello.</summary>
    public int MaxHistoryMessages { get; set; } = 40;

    /// <summary>
    /// Messaggi dell'utente (compresa l'idea iniziale) dopo i quali, se mancano ancora elementi indispensabili
    /// alla bozza, il portale smette di fare domande: riassume, propone valori ragionevoli per ciò che manca
    /// e invita a generare la bozza. L'utente può comunque continuare a scrivere.
    /// </summary>
    public int WrapUpAfterUserMessages { get; set; } = 4;

    /// <summary>Righe di inventario (pezzo + colore) inviate al modello con il vincolo "solo pezzi propri".</summary>
    public int MaxInventoryLines { get; set; } = 400;

    /// <summary>
    /// Tentativi del progettista per ottenere una scena che il motore riesce a costruire senza modifiche;
    /// dopo l'ultimo il motore corregge da solo l'ultima scena (rimuovendo ciò che non regge).
    /// </summary>
    public int MaxDesignAttempts { get; set; } = 3;

    /// <summary>
    /// Token massimi della risposta con il progetto completo. Una scena a componenti ne richiede poche
    /// centinaia: un limite basso interrompe presto le generazioni che girano a vuoto.
    /// </summary>
    public int MaxBuildOutputTokens { get; set; } = 4000;
}
