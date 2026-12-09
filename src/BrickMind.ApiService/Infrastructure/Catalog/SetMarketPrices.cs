namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>Prezzo di listino ufficiale LEGO (anche quello finale, per i set non più in commercio).</summary>
/// <param name="Region">Regione di LEGO.com da cui proviene il prezzo (es. <c>DE</c>).</param>
public sealed record RetailPrice(decimal Amount, string Currency, string Region, string Source);

/// <summary>Prezzi del mercato dei collezionisti: media delle vendite recenti, per set nuovi e usati.</summary>
/// <param name="NewSales">Numero di vendite di set nuovi considerate nella media.</param>
/// <param name="UsedSales">Numero di vendite di set usati considerate nella media.</param>
public sealed record CollectorPrice(
    decimal? NewAverage,
    int NewSales,
    decimal? UsedAverage,
    int UsedSales,
    string Currency,
    string Source);

/// <summary>Prezzi di un set letti dalle fonti esterne. Ogni prezzo è <c>null</c> se non disponibile.</summary>
public sealed record SetMarketPrices(RetailPrice? Retail, CollectorPrice? Collector)
{
    public static readonly SetMarketPrices None = new(null, null);
}

/// <summary>Sorgente dei prezzi di listino e di mercato di un set.</summary>
public interface ISetPriceSource
{
    /// <summary>
    /// Prezzi noti del set. Non lancia eccezioni per i servizi esterni non raggiungibili:
    /// il prezzo corrispondente resta semplicemente <c>null</c>.
    /// </summary>
    Task<SetMarketPrices> GetPricesAsync(string setNumber, CancellationToken cancellationToken);
}
