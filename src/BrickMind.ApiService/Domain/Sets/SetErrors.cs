using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Domain.Sets;

public static class SetErrors
{
    public static readonly Error InvalidSetNumber =
        Error.Validation(new Dictionary<string, string[]>
        {
            ["setNumber"] = ["Numero di set non valido. Esempi: 75192 oppure 75192-1."]
        });

    public static Error NotFoundInCatalog(string setNumber) =>
        Error.NotFound("Sets.NotFoundInCatalog", $"Il set {setNumber} non esiste nel catalogo.");

    public static readonly Error CatalogUnavailable =
        Error.Unavailable("Sets.CatalogUnavailable", "Il catalogo dei set non è al momento raggiungibile. Riprova più tardi.");

    public static readonly Error NotFound =
        Error.NotFound("Sets.NotFound", "Set non trovato nella tua collezione.");

    public static Error AlreadyInCollection(string setNumber) =>
        Error.Conflict("Sets.AlreadyInCollection", $"Il set {setNumber} è già nella tua collezione: modificane la quantità.");
}
