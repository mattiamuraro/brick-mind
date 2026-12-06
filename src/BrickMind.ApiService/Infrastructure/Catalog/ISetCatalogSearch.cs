namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>Set trovato con una ricerca testuale (dati sintetici, senza inventario).</summary>
public sealed record CatalogSearchResult(string SetNumber, string Name, int? Year, int NumParts, string? ImageUrl);

/// <summary>Ricerca testuale dei set nel catalogo (per nome).</summary>
public interface ISetCatalogSearch
{
    /// <summary>
    /// Set il cui nome corrisponde al testo, dal più grande al più piccolo.
    /// Lancia un'eccezione se il servizio esterno non è raggiungibile o non è configurato.
    /// </summary>
    Task<IReadOnlyList<CatalogSearchResult>> SearchAsync(string text, int limit, CancellationToken cancellationToken);
}
