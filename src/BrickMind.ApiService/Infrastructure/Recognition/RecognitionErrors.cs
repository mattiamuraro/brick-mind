using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Recognition;

public static class RecognitionErrors
{
    public static readonly Error Disabled =
        Error.Unavailable("Recognition.Disabled", "Il riconoscimento da foto non è configurato su questo server.");

    public static readonly Error Unavailable =
        Error.Unavailable(
            "Recognition.Unavailable",
            "Il servizio di riconoscimento non risponde. Se è il primo avvio il modello potrebbe essere ancora in download: riprova tra qualche minuto.");

    public static readonly Error InvalidResponse =
        Error.Failure("Recognition.InvalidResponse", "Il modello di riconoscimento ha restituito una risposta non valida. Riprova con un'altra foto.");
}
