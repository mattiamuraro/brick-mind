namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>Configurazione della sezione <c>PartsCatalog</c> (catalogo e inventario dei pezzi).</summary>
public sealed class PartsCatalogOptions
{
    public const string SectionName = "PartsCatalog";

    /// <summary>Se <c>false</c> il servizio in background non importa nulla (il catalogo resta quello già salvato).</summary>
    public bool ImportEnabled { get; set; } = true;

    /// <summary>
    /// Attesa dopo l'avvio prima dell'importazione iniziale (eseguita sempre all'avvio): l'avvio dell'API resta rapido.
    /// </summary>
    public TimeSpan StartupDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Quando ripetere l'importazione, come espressione cron a 5 campi (minuto ora giorno mese giorno-settimana),
    /// es. <c>0 4 * * *</c> ogni giorno alle 4:00, <c>0 */6 * * *</c> ogni 6 ore, <c>30 2 * * 1</c> il lunedì alle 2:30.
    /// Rebrickable rigenera le esportazioni ogni giorno; se i file non sono cambiati (stesso ETag) non si scarica nulla.
    /// </summary>
    public string ImportSchedule { get; set; } = DefaultImportSchedule;

    public const string DefaultImportSchedule = "0 4 * * *";

    /// <summary>Fuso orario di <see cref="ImportSchedule"/> (id IANA, es. <c>Europe/Rome</c>); vuoto = quello del server.</summary>
    public string? ImportTimeZone { get; set; }

    /// <summary>Attesa prima di riprovare dopo un'importazione fallita (se arriva prima della successiva pianificata).</summary>
    public TimeSpan RetryInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Durata massima di un'importazione: oltre, un'altra istanza può riprenderla.</summary>
    public TimeSpan ImportLease { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Pezzi salvati per transazione.</summary>
    public int ImportBatchSize { get; set; } = 1000;

    /// <summary>Indirizzo delle esportazioni CSV di Rebrickable.</summary>
    public Uri DownloadsAddress { get; set; } = new("https://cdn.rebrickable.com/media/downloads/");

    /// <summary>
    /// Un pezzo è considerato in produzione se compare in un set uscito negli ultimi N anni (incluso l'anno corrente):
    /// i set dell'anno in corso sono spesso ancora incompleti nel catalogo.
    /// </summary>
    public int InProductionYears { get; set; } = 2;

    /// <summary>Dopo quanto tempo peso e misure (BrickLink) vengono riletti.</summary>
    public TimeSpan PhysicalDataCacheDuration { get; set; } = TimeSpan.FromDays(90);

    /// <summary>
    /// Pezzi di cui importare peso e misure in background ogni 24 ore (letture della scheda di dettaglio comprese).
    /// Le API di BrickLink concedono circa 5.000 chiamate al giorno, condivise con i prezzi: il valore predefinito ne
    /// lascia la maggior parte libere. 0 disattiva l'importazione in background (resta la lettura su richiesta).
    /// </summary>
    public int PhysicalDataDailyLimit { get; set; } = 1000;

    /// <summary>Pausa tra un pezzo e l'altro dell'importazione di peso e misure, per non saturare le API esterne.</summary>
    public TimeSpan PhysicalDataRequestDelay { get; set; } = TimeSpan.FromSeconds(1.5);

    /// <summary>Per quanto tempo la disponibilità sul mercato (BrickLink) resta in cache in memoria.</summary>
    public TimeSpan MarketCacheDuration { get; set; } = TimeSpan.FromHours(6);

    /// <summary>Pianificazione e fuso orario; eccezione se l'espressione o il fuso non sono validi.</summary>
    public (Cronos.CronExpression Schedule, TimeZoneInfo TimeZone) ParseSchedule() =>
        (Cronos.CronExpression.Parse(ImportSchedule, Cronos.CronFormat.Standard),
            string.IsNullOrWhiteSpace(ImportTimeZone) ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(ImportTimeZone));

    public bool TryParseSchedule(out string? error)
    {
        try
        {
            ParseSchedule();
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is Cronos.CronFormatException or TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }
    }
}
