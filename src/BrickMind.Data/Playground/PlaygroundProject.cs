using BrickMind.Data.Users;

namespace BrickMind.Data.Playground;

/// <summary>Fase di un progetto del Playground.</summary>
public enum PlaygroundProjectStatus
{
    /// <summary>L'utente descrive l'idea e il portale fa domande per raffinarla.</summary>
    Ideation = 0,

    /// <summary>Esiste una bozza che l'utente può ancora far modificare.</summary>
    Draft = 1,

    /// <summary>Progetto completo generato (pezzi e istruzioni): non più modificabile.</summary>
    Completed = 2
}

/// <summary>
/// Lavoro del portale eseguito in background: le risposte del modello locale richiedono da secondi a minuti,
/// quindi non tengono occupata la richiesta dell'utente.
/// </summary>
public enum PlaygroundJobKind
{
    None = 0,

    /// <summary>Risposta all'ultimo messaggio dell'utente (anche alla prima idea del progetto).</summary>
    Reply = 1,

    /// <summary>Generazione (o rigenerazione) della bozza dalla conversazione.</summary>
    Draft = 2,

    /// <summary>Generazione del progetto completo dalla bozza.</summary>
    Build = 3
}

/// <summary>Stato del lavoro in background di un progetto (al massimo uno alla volta).</summary>
public enum PlaygroundJobState
{
    /// <summary>Nessun lavoro in corso.</summary>
    None = 0,

    /// <summary>Richiesto, in attesa che il servizio in background lo prenda in carico.</summary>
    Queued = 1,

    /// <summary>In corso.</summary>
    Running = 2,

    /// <summary>Non riuscito: <see cref="PlaygroundProject.JobError"/> spiega il motivo; si può riprovare.</summary>
    Failed = 3
}

/// <summary>
/// Costruzione ideata da un utente nel Playground: conversazione con il portale, bozza corrente
/// e progetto completo. Bozza e progetto sono salvati come JSON, interpretato dall'API.
/// </summary>
public sealed class PlaygroundProject
{
    public const int TitleMaxLength = 120;
    public const int ColorRgbLength = 6;
    public const int JobErrorMaxLength = 500;

    /// <summary>Limite ai messaggi di una conversazione (domande, risposte e raffinamenti).</summary>
    public const int MaxMessages = 200;

    private readonly List<PlaygroundMessage> _messages = [];

    // Richiesto da EF Core.
    private PlaygroundProject()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public User? User { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public PlaygroundProjectStatus Status { get; private set; }

    /// <summary>Il progetto deve usare solo i pezzi presenti nei set della collezione dell'utente.</summary>
    public bool UseOwnedPartsOnly { get; private set; }

    /// <summary>
    /// Evidenzia i pezzi che l'utente non possiede (rilevante quando <see cref="UseOwnedPartsOnly"/> è falso:
    /// con i soli pezzi propri il confronto con la collezione è sempre mostrato).
    /// </summary>
    public bool HighlightMissingParts { get; private set; }

    /// <summary>
    /// Le informazioni bastano per una bozza: lo ritiene il portale, oppure il riepilogo contiene gli elementi
    /// indispensabili, oppure la conversazione è abbastanza lunga da proporre valori predefiniti.
    /// </summary>
    public bool IsReadyForDraft { get; private set; }

    /// <summary>Numero di bozze generate (0 finché non ne esiste una).</summary>
    public int DraftVersion { get; private set; }

    public string? DraftJson { get; private set; }

    public string? BuildJson { get; private set; }

    /// <summary>
    /// Numero di progetti completi generati (0 = nessuno): cambia a ogni rigenerazione e rende univoco
    /// l'indirizzo delle immagini del modello e dei passi.
    /// </summary>
    public int BuildVersion { get; private set; }

    /// <summary>
    /// Riepilogo (JSON) di ciò che l'utente ha deciso durante l'ideazione: il portale lo aggiorna a ogni risposta
    /// e lo rilegge al turno successivo, così non rifà domande già risolte.
    /// </summary>
    public string? BriefJson { get; private set; }

    /// <summary>
    /// Ultimo schizzo 3D (scena di solidi, JSON) mostrato come anteprima durante ideazione e bozza;
    /// la generazione del progetto completo parte da questo.
    /// </summary>
    public string? PreviewSceneJson { get; private set; }

    /// <summary>Numero di schizzi ricevuti (0 = nessuna anteprima): rende univoco l'indirizzo dell'immagine.</summary>
    public int PreviewVersion { get; private set; }

    /// <summary>Lavoro in background corrente (o l'ultimo non riuscito).</summary>
    public PlaygroundJobKind JobKind { get; private set; }

    /// <summary>
    /// Stato del lavoro in background. È anche il token di concorrenza del progetto: se l'utente annulla
    /// un lavoro mentre il servizio in background lo sta completando, il salvataggio del servizio fallisce
    /// invece di sovrascrivere l'annullamento.
    /// </summary>
    public PlaygroundJobState JobState { get; private set; }

    /// <summary>Momento della richiesta del lavoro in corso (o dell'ultimo non riuscito): ordina la coda.</summary>
    public DateTime? JobRequestedAtUtc { get; private set; }

    /// <summary>Motivo dell'ultimo lavoro non riuscito, da mostrare all'utente.</summary>
    public string? JobError { get; private set; }

    /// <summary>Un lavoro è in attesa o in corso: conversazione e bozza non si possono modificare.</summary>
    public bool IsBusy => JobState is PlaygroundJobState.Queued or PlaygroundJobState.Running;

    /// <summary>La generazione del progetto completo è in attesa o in corso.</summary>
    public bool IsBuilding => IsBusy && JobKind == PlaygroundJobKind.Build;

    /// <summary>Pezzi stimati dalla bozza o contati nel progetto completo (per elenco e ordinamento).</summary>
    public int PartCount { get; private set; }

    /// <summary>Colore principale della costruzione, in esadecimale senza <c>#</c> (copertina nella griglia).</summary>
    public string? CoverColorRgb { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public IReadOnlyList<PlaygroundMessage> Messages => _messages;

    public static PlaygroundProject Create(
        Guid userId,
        string title,
        bool useOwnedPartsOnly,
        bool highlightMissingParts,
        DateTime nowUtc)
    {
        var project = new PlaygroundProject
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Status = PlaygroundProjectStatus.Ideation,
            CreatedAtUtc = nowUtc
        };
        project.Rename(title, nowUtc);
        project.UpdateOptions(useOwnedPartsOnly, highlightMissingParts, nowUtc);
        return project;
    }

    public bool IsCompleted => Status == PlaygroundProjectStatus.Completed;

    /// <summary>
    /// Il progetto completo si può (ri)generare dalla bozza: prima volta da una bozza, oppure di nuovo su un
    /// progetto completato (il modello linguistico non dà sempre lo stesso risultato).
    /// </summary>
    public bool CanGenerateBuild =>
        DraftJson is not null && Status is PlaygroundProjectStatus.Draft or PlaygroundProjectStatus.Completed;

    public bool CanAddMessages => !IsCompleted && !IsBusy && _messages.Count + 2 <= MaxMessages;

    public PlaygroundMessage AddMessage(PlaygroundMessageRole role, string content, DateTime nowUtc)
    {
        EnsureNotCompleted();
        if (_messages.Count >= MaxMessages)
        {
            throw new InvalidOperationException("La conversazione ha raggiunto il numero massimo di messaggi.");
        }

        var message = PlaygroundMessage.Create(Id, _messages.Count + 1, role, content, nowUtc);
        _messages.Add(message);
        UpdatedAtUtc = nowUtc;
        return message;
    }

    /// <summary>Esito di una risposta del portale durante l'ideazione.</summary>
    public void ApplyReply(bool isReadyForDraft, string? suggestedTitle, DateTime nowUtc)
    {
        EnsureNotCompleted();
        IsReadyForDraft = isReadyForDraft;

        // Il titolo proposto dal portale sostituisce quello provvisorio solo prima della prima bozza.
        if (DraftVersion == 0 && !string.IsNullOrWhiteSpace(suggestedTitle))
        {
            Rename(suggestedTitle, nowUtc);
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Riepilogo aggiornato delle decisioni dell'utente (solo durante l'ideazione).</summary>
    public void SetBrief(string briefJson, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(briefJson);
        EnsureNotCompleted();

        BriefJson = briefJson;
        UpdatedAtUtc = nowUtc;
    }

    public void SetDraft(string draftJson, string title, int estimatedPartCount, string? coverColorRgb, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(draftJson);
        EnsureNotCompleted();
        EnsureNotBuilding();

        DraftJson = draftJson;
        DraftVersion++;
        Status = PlaygroundProjectStatus.Draft;
        IsReadyForDraft = true;
        PartCount = Math.Max(0, estimatedPartCount);
        CoverColorRgb = NormalizeColor(coverColorRgb);
        Rename(title, nowUtc);
    }

    /// <summary>Nuovo schizzo 3D dell'anteprima.</summary>
    public void SetPreview(string sceneJson, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneJson);
        EnsureNotCompleted();

        PreviewSceneJson = sceneJson;
        PreviewVersion++;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Accoda un lavoro del portale. Il progetto completo si genera a partire da una bozza e, una volta
    /// completato, si può solo rigenerare (la conversazione e la bozza restano chiuse).
    /// </summary>
    public void RequestJob(PlaygroundJobKind kind, DateTime nowUtc)
    {
        if (kind == PlaygroundJobKind.None)
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        EnsureNotBusy();
        if (kind != PlaygroundJobKind.Build)
        {
            EnsureNotCompleted();
        }
        else if (!CanGenerateBuild)
        {
            throw new InvalidOperationException("Il progetto completo si genera a partire da una bozza.");
        }

        JobKind = kind;
        JobState = PlaygroundJobState.Queued;
        JobRequestedAtUtc = nowUtc;
        JobError = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Rimette in coda il lavoro non riuscito.</summary>
    public void RetryJob(DateTime nowUtc)
    {
        if (JobState != PlaygroundJobState.Failed)
        {
            throw new InvalidOperationException("Nessun lavoro non riuscito da riprovare.");
        }

        RequestJob(JobKind, nowUtc);
    }

    /// <summary>Il servizio in background inizia il lavoro.</summary>
    public void StartJob(DateTime nowUtc)
    {
        if (!IsBusy)
        {
            throw new InvalidOperationException("Nessun lavoro richiesto per questo progetto.");
        }

        JobState = PlaygroundJobState.Running;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Lavoro interrotto (es. riavvio del servizio): torna in coda.</summary>
    public void RequeueJob()
    {
        if (JobState == PlaygroundJobState.Running)
        {
            JobState = PlaygroundJobState.Queued;
        }
    }

    public void FailJob(string error, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        if (!IsBusy)
        {
            throw new InvalidOperationException("Nessun lavoro in corso per questo progetto.");
        }

        var trimmed = error.Trim();
        JobState = PlaygroundJobState.Failed;
        JobError = trimmed.Length <= JobErrorMaxLength ? trimmed : trimmed[..JobErrorMaxLength];
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Lavoro concluso: i suoi risultati sono già stati applicati al progetto.</summary>
    public void FinishJob(DateTime nowUtc)
    {
        if (!IsBusy)
        {
            throw new InvalidOperationException("Nessun lavoro in corso per questo progetto.");
        }

        ClearJob();
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Annulla il lavoro in attesa o in corso, oppure archivia quello non riuscito.
    /// Restituisce il tipo di lavoro annullato.
    /// </summary>
    public PlaygroundJobKind CancelJob(DateTime nowUtc)
    {
        if (JobState == PlaygroundJobState.None)
        {
            throw new InvalidOperationException("Nessun lavoro da annullare.");
        }

        var kind = JobKind;
        ClearJob();
        UpdatedAtUtc = nowUtc;
        return kind;
    }

    /// <summary>Progetto completo generato (la prima volta o rigenerato): sostituisce il precedente.</summary>
    public void Complete(string buildJson, string title, int partCount, string? coverColorRgb, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(buildJson);
        if (!CanGenerateBuild)
        {
            throw new InvalidOperationException("Il progetto completo si genera a partire da una bozza.");
        }

        ClearJob();

        BuildJson = buildJson;
        BuildVersion++;
        Status = PlaygroundProjectStatus.Completed;
        PartCount = Math.Max(0, partCount);
        CoverColorRgb = NormalizeColor(coverColorRgb) ?? CoverColorRgb;
        Rename(title, nowUtc);
    }

    public void Rename(string title, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var trimmed = title.Trim();
        Title = trimmed.Length <= TitleMaxLength ? trimmed : trimmed[..TitleMaxLength].TrimEnd();
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Cambia le opzioni sui pezzi. Dopo il completamento resta modificabile solo l'evidenziazione:
    /// il vincolo sui pezzi propri ha effetto sulla generazione, che è già avvenuta.
    /// </summary>
    public void UpdateOptions(bool useOwnedPartsOnly, bool highlightMissingParts, DateTime nowUtc)
    {
        if ((IsCompleted || IsBuilding) && useOwnedPartsOnly != UseOwnedPartsOnly)
        {
            throw new InvalidOperationException("Il vincolo sui pezzi non è modificabile durante o dopo la generazione.");
        }

        UseOwnedPartsOnly = useOwnedPartsOnly;
        HighlightMissingParts = highlightMissingParts;
        UpdatedAtUtc = nowUtc;
    }

    private void EnsureNotBuilding()
    {
        if (IsBuilding)
        {
            throw new InvalidOperationException("La generazione del progetto completo è in corso.");
        }
    }

    private void EnsureNotBusy()
    {
        if (IsBusy)
        {
            throw new InvalidOperationException("Il portale sta già lavorando a questo progetto.");
        }
    }

    private void ClearJob()
    {
        JobKind = PlaygroundJobKind.None;
        JobState = PlaygroundJobState.None;
        JobError = null;
    }

    private void EnsureNotCompleted()
    {
        if (IsCompleted)
        {
            throw new InvalidOperationException("Il progetto è completato e non è più modificabile.");
        }
    }

    private static string? NormalizeColor(string? rgb)
    {
        var value = rgb?.Trim().TrimStart('#');
        return value is { Length: ColorRgbLength } && value.All(Uri.IsHexDigit) ? value.ToUpperInvariant() : null;
    }
}
