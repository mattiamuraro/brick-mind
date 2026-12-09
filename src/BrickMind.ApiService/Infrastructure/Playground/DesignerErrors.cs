using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Playground;

public static class DesignerErrors
{
    public static readonly Error Disabled =
        Error.Unavailable("Playground.Disabled", "Il Playground non è configurato su questo server.");

    public static readonly Error Unavailable =
        Error.Unavailable(
            "Playground.Unavailable",
            "Il progettista non risponde. Se è il primo avvio il modello potrebbe essere ancora in download: riprova tra qualche minuto.");

    public static readonly Error TimedOut =
        Error.Unavailable(
            "Playground.TimedOut",
            "Il progettista ha impiegato troppo tempo a rispondere. Riprova: se succede ancora, prova a semplificare la richiesta.");

    public static readonly Error InvalidResponse =
        Error.Failure("Playground.InvalidResponse", "Il progettista ha restituito una risposta non valida. Riprova.");
}
