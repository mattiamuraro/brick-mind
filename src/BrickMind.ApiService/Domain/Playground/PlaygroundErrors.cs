using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Domain.Playground;

public static class PlaygroundErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Playground.NotFound", "Progetto non trovato.");

    public static readonly Error Completed =
        Error.Conflict("Playground.Completed", "Il progetto è già completo e non è più modificabile.");

    public static readonly Error DraftRequired =
        Error.Conflict("Playground.DraftRequired", "Genera prima una bozza: il progetto completo parte dalla bozza approvata.");

    public static readonly Error Building =
        Error.Conflict(
            "Playground.Building",
            "Il progetto completo è in generazione: attendi che sia pronto (o che la generazione fallisca) prima di modificare la bozza.");

    public static readonly Error Busy =
        Error.Conflict(
            "Playground.Busy",
            "Il portale sta già lavorando a questo progetto: attendi la sua risposta (o annullala) prima di continuare.");

    public static Error TooManyJobs(int max) =>
        Error.TooManyRequests(
            "Playground.TooManyJobs",
            max == 1
                ? "Il portale sta già lavorando a un tuo progetto: attendi che finisca (o annulla la richiesta) prima di chiederne un'altra."
                : $"Il portale sta già lavorando a {max} tuoi progetti: attendi che uno finisca (o annulla una richiesta) prima di chiederne un'altra.");

    public static readonly Error NoJob =
        Error.Conflict("Playground.NoJob", "Il portale non sta lavorando a questo progetto: non c'è nulla da annullare.");

    public static readonly Error NothingToRetry =
        Error.Conflict("Playground.NothingToRetry", "Non c'è nessuna richiesta non riuscita da riprovare.");

    public static readonly Error ConversationTooLong =
        Error.Conflict(
            "Playground.ConversationTooLong",
            "La conversazione ha raggiunto il limite di messaggi: genera il progetto completo o inizia un nuovo progetto.");

    public static readonly Error OwnedPartsLocked =
        Error.Conflict(
            "Playground.OwnedPartsLocked",
            "In un progetto completo non si può cambiare il vincolo sui pezzi: è stato applicato durante la generazione.");

    public static readonly Error ModelUnavailable =
        Error.NotFound("Playground.ModelUnavailable", "Il progetto non ha un modello 3D: generalo di nuovo per ottenere immagini e file LDraw.");

    public static readonly Error PreviewUnavailable =
        Error.NotFound("Playground.PreviewUnavailable", "Il progetto non ha ancora un'anteprima.");

    public static readonly Error StepNotFound =
        Error.NotFound("Playground.StepNotFound", "Passo delle istruzioni inesistente.");
}
