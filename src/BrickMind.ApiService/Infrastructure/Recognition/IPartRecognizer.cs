using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>Pezzo ipotizzato dal riconoscitore (non ancora cercato nel catalogo).</summary>
/// <param name="Name">Nome nello stile del catalogo, es. <c>Brick 2 x 4</c> o <c>Plate 1 x 2</c>.</param>
/// <param name="PartNumber">Codice stampato sul pezzo, se leggibile nella foto.</param>
/// <param name="Confidence">Confidenza stimata, tra 0 e 1.</param>
public sealed record RecognizedPart(string Name, string? PartNumber, double Confidence);

/// <param name="Candidates">Ipotesi ordinate dalla più probabile.</param>
/// <param name="ColorName">Colore del pezzo con il nome del catalogo (es. <c>Light Bluish Gray</c>).</param>
/// <param name="Description">Breve descrizione di ciò che il modello vede nella foto.</param>
public sealed record PartRecognition(IReadOnlyList<RecognizedPart> Candidates, string? ColorName, string? Description);

/// <summary>
/// Individua il pezzo LEGO in una foto. Implementazioni intercambiabili tramite <see cref="RecognitionOptions.Provider"/>,
/// come per <see cref="ISetRecognizer"/>.
/// </summary>
public interface IPartRecognizer
{
    Task<Result<PartRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken);
}

/// <summary>Provider <c>Disabled</c>: ogni richiesta fallisce con <see cref="RecognitionErrors.Disabled"/>.</summary>
public sealed class DisabledPartRecognizer : IPartRecognizer
{
    public Task<Result<PartRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<PartRecognition>>(RecognitionErrors.Disabled);
}

/// <summary>
/// Riconoscitore fittizio (provider <c>Sample</c>): ignora la foto e propone sempre gli stessi pezzi, pensati per il
/// catalogo dei pezzi <c>Sample</c>: un codice valido, un nome scritto in forma compatta e un pezzo inesistente.
/// </summary>
public sealed class SamplePartRecognizer : IPartRecognizer
{
    public static readonly PartRecognition Recognition = new(
        [
            new RecognizedPart("Brick 2 x 4", "3001", 0.9),
            new RecognizedPart("Plate 2x4", null, 0.5),
            new RecognizedPart("Wheel Hub 99 x 99", null, 0.2)
        ],
        "Red",
        "Un mattoncino rettangolare rosso con 8 bottoncini.");

    public Task<Result<PartRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<PartRecognition>>(Recognition);
}
