namespace BrickMind.ApiService.Infrastructure.Catalog;

public enum CatalogProvider
{
    /// <summary>Rebrickable (dati, pezzi) + Brickset (disponibilità e foto aggiuntive, opzionale).</summary>
    External = 0,

    /// <summary>Piccolo catalogo in memoria: per test e sviluppo offline, senza chiavi API.</summary>
    Sample = 1
}

/// <summary>Configurazione della sezione <c>Catalog</c>.</summary>
public sealed class CatalogOptions
{
    public const string SectionName = "Catalog";

    public CatalogProvider Provider { get; set; } = CatalogProvider.External;

    /// <summary>Chiave API di Rebrickable (obbligatoria con <see cref="CatalogProvider.External"/>).</summary>
    public string? RebrickableApiKey { get; set; }

    /// <summary>Chiave API di Brickset: se assente la disponibilità del set resta "non nota".</summary>
    public string? BricksetApiKey { get; set; }

    /// <summary>Dopo quanto tempo i dati in cache vengono riletti dal catalogo esterno.</summary>
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromDays(7);

    /// <summary>Credenziali OAuth di BrickLink per i prezzi del mercato dei collezionisti (opzionali).</summary>
    public BrickLinkCredentials BrickLink { get; set; } = new();

    /// <summary>Per quanto tempo i prezzi di listino e di mercato restano in cache (in memoria).</summary>
    public TimeSpan PriceCacheDuration { get; set; } = TimeSpan.FromHours(12);
}

/// <summary>
/// Credenziali delle API di BrickLink (https://www.bricklink.com/v3/api.page): si ottengono registrando
/// un "access token" dalla pagina API dell'account venditore. Senza credenziali il prezzo dei collezionisti non è disponibile.
/// </summary>
public sealed class BrickLinkCredentials
{
    public string? ConsumerKey { get; set; }

    public string? ConsumerSecret { get; set; }

    public string? TokenValue { get; set; }

    public string? TokenSecret { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ConsumerKey) &&
        !string.IsNullOrWhiteSpace(ConsumerSecret) &&
        !string.IsNullOrWhiteSpace(TokenValue) &&
        !string.IsNullOrWhiteSpace(TokenSecret);
}
