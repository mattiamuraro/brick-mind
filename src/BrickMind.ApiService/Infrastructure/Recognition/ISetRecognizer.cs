using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>Set ipotizzato dal riconoscitore (non ancora verificato sul catalogo).</summary>
/// <param name="SetNumber">Numero letto o ipotizzato, così come restituito dal modello.</param>
/// <param name="Name">Nome ipotizzato dal modello (solo informativo).</param>
/// <param name="Confidence">Confidenza stimata, tra 0 e 1.</param>
public sealed record RecognizedSet(string SetNumber, string? Name, double Confidence);

/// <param name="Candidates">Ipotesi ordinate dalla più probabile.</param>
/// <param name="Description">Breve descrizione di ciò che il modello vede nella foto.</param>
public sealed record SetRecognition(IReadOnlyList<RecognizedSet> Candidates, string? Description);

/// <summary>
/// Individua i set presenti in una foto (scatola, istruzioni o modello montato).
/// Implementazioni intercambiabili tramite <see cref="RecognitionOptions.Provider"/>.
/// </summary>
public interface ISetRecognizer
{
    Task<Result<SetRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken);
}
