namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>Dati di un set letti da una sorgente esterna, indipendenti dal provider.</summary>
public sealed record ExternalSetData(
    string SetNumber,
    string Name,
    int? Year,
    int NumParts,
    string? ImageUrl,
    bool? IsAvailable,
    IReadOnlyList<string> ImageUrls,
    IReadOnlyList<ExternalSetPart> Parts);

public sealed record ExternalSetPart(
    string PartNumber,
    string Name,
    string ColorName,
    string? ColorRgb,
    int Quantity,
    bool IsSpare,
    string? ImageUrl);

/// <summary>Sorgente dei dati di catalogo.</summary>
public interface ISetCatalogSource
{
    /// <summary>
    /// Restituisce i dati del set oppure <c>null</c> se il set non esiste.
    /// Lancia un'eccezione se il servizio esterno non è raggiungibile o non è configurato.
    /// </summary>
    Task<ExternalSetData?> FindAsync(string setNumber, CancellationToken cancellationToken);
}

/// <summary>Il catalogo esterno non è configurato (es. chiave API mancante).</summary>
public sealed class CatalogNotConfiguredException(string message) : Exception(message);
