namespace BrickMind.ApiService.Infrastructure.Recognition;

public enum RecognitionProvider
{
    /// <summary>Riconoscimento non configurato: l'endpoint risponde 503.</summary>
    Disabled = 0,

    /// <summary>Modello vision locale servito da Ollama (container gestito dall'AppHost).</summary>
    Ollama = 1,

    /// <summary>
    /// Qualunque servizio con API compatibile OpenAI (OpenAI, Azure OpenAI v1, OpenRouter, vLLM, LM Studio…).
    /// </summary>
    OpenAI = 2,

    /// <summary>Riconoscitore fittizio deterministico: per test e sviluppo senza modello.</summary>
    Sample = 3
}

/// <summary>Configurazione della sezione <c>Recognition</c>.</summary>
public sealed class RecognitionOptions
{
    public const string SectionName = "Recognition";

    /// <summary>
    /// Nome della connection string del modello vision, nel formato
    /// <c>Endpoint=…;Model=…;Key=…</c> (la chiave è facoltativa con Ollama).
    /// </summary>
    public const string ConnectionStringName = "vision";

    public RecognitionProvider Provider { get; set; } = RecognitionProvider.Disabled;

    /// <summary>
    /// Tempo massimo per una risposta del modello. Il primo caricamento in memoria di un modello locale
    /// può richiedere alcuni minuti: un valore troppo basso causa ripetizioni inutili della richiesta.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Carica il modello all'avvio dell'API con una richiesta minima, così la prima foto non
    /// attende il caricamento. Utile con i modelli locali, superfluo con i servizi cloud.
    /// </summary>
    public bool WarmUp { get; set; }

    /// <summary>Numero massimo di set proposti all'utente.</summary>
    public int MaxCandidates { get; set; } = 3;
}
