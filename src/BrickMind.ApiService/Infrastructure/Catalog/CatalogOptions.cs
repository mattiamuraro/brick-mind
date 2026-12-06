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
}
