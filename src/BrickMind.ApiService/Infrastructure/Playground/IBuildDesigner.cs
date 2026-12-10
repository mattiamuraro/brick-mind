using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Infrastructure.Playground;

public sealed record DesignMessage(PlaygroundMessageRole Role, string Content);

/// <summary>Contesto di una richiesta al progettista.</summary>
/// <param name="Conversation">Conversazione, dal messaggio più vecchio; l'ultimo è dell'utente.</param>
/// <param name="CurrentDraft">Bozza corrente, se esiste.</param>
/// <param name="AvailableParts">
/// Valorizzato solo se l'utente vuole usare unicamente i propri pezzi: il progettista deve limitarsi a questi.
/// </param>
/// <param name="Feedback">Correzione richiesta dal server su una risposta precedente (es. pezzi non disponibili).</param>
/// <param name="Sketch">Ultimo schizzo 3D mostrato all'utente come anteprima: il progettista lo raffina.</param>
/// <param name="Brief">Riepilogo di ciò che l'utente ha già deciso durante l'ideazione.</param>
public sealed record DesignRequest(
    IReadOnlyList<DesignMessage> Conversation,
    DesignDraft? CurrentDraft,
    IReadOnlyList<InventoryPart>? AvailableParts = null,
    string? Feedback = null,
    BuildScene? Sketch = null,
    DesignBrief? Brief = null)
{
    /// <summary>Messaggi scritti dall'utente nella conversazione (compresa l'idea iniziale).</summary>
    public int UserMessages => Conversation.Count(m => m.Role == PlaygroundMessageRole.User);
}

/// <summary>Risposta del portale a un messaggio dell'utente.</summary>
/// <param name="ReadyForDraft">Le informazioni bastano per proporre la generazione della bozza.</param>
/// <param name="Title">Titolo breve proposto per il progetto.</param>
/// <param name="Draft">Bozza aggiornata, solo se esisteva già e il messaggio ne chiedeva una modifica.</param>
/// <param name="Sketch">
/// Schizzo 3D aggiornato (anteprima del risultato), se l'idea è abbastanza concreta da disegnarla.
/// </param>
/// <param name="Brief">
/// Riepilogo aggiornato delle decisioni dell'utente (solo durante l'ideazione); i campi assenti restano come prima.
/// </param>
public sealed record DesignerReply(
    string Message,
    bool ReadyForDraft,
    string? Title,
    DesignDraft? Draft,
    BuildScene? Sketch = null,
    DesignBrief? Brief = null);

/// <summary>Bozza proposta dal progettista con lo schizzo 3D che la rappresenta.</summary>
public sealed record DraftProposal(DesignDraft Draft, BuildScene? Sketch = null);

/// <summary>
/// Progettista di costruzioni: raffina l'idea con l'utente, propone una bozza e genera il progetto completo.
/// Implementazioni intercambiabili tramite <see cref="PlaygroundOptions.Provider"/>.
/// </summary>
public interface IBuildDesigner
{
    Task<Result<DesignerReply>> ReplyAsync(DesignRequest request, CancellationToken cancellationToken);

    Task<Result<DraftProposal>> DraftAsync(DesignRequest request, CancellationToken cancellationToken);

    /// <summary>Forma e colori del modello finale; i pezzi e le istruzioni li ricava il motore di costruzione.</summary>
    Task<Result<DesignedModel>> BuildAsync(DesignRequest request, CancellationToken cancellationToken);
}
