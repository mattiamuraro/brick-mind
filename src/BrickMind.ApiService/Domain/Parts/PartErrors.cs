using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Domain.Parts;

public static class PartErrors
{
    public static Error NotFound(string partNumber) =>
        Error.NotFound("Parts.NotFound", $"Il pezzo {partNumber} non è presente nel catalogo.");

    public static Error ColorNotFound(string partNumber, int colorId) =>
        Error.NotFound("Parts.ColorNotFound", $"Il pezzo {partNumber} non esiste nel colore {colorId}.");

    public static readonly Error MarketUnavailable =
        Error.Unavailable("Parts.MarketUnavailable", "La disponibilità sul mercato non è al momento raggiungibile. Riprova più tardi.");
}
