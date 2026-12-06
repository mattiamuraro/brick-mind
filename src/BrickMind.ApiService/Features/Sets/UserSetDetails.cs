using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Features.Sets;

/// <summary>Set della collezione con i dati completi del catalogo (risposta di dettaglio, creazione e modifica).</summary>
public sealed record UserSetDetails(
    Guid Id,
    int Quantity,
    string? Notes,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    CatalogSetDetails Set)
{
    public static UserSetDetails From(UserSet userSet, CatalogSet set) =>
        new(
            userSet.Id,
            userSet.Quantity,
            userSet.Notes,
            userSet.CreatedAtUtc,
            userSet.UpdatedAtUtc,
            CatalogSetDetails.From(set));
}
