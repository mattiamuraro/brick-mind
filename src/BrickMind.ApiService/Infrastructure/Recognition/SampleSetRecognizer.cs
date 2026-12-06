using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>
/// Riconoscitore fittizio (provider <c>Sample</c>): ignora la foto e propone sempre gli stessi set,
/// pensati per il catalogo <c>Sample</c>. Il secondo candidato non esiste nel catalogo e il terzo
/// duplica il primo, così da esercitare filtro e deduplicazione.
/// </summary>
public sealed class SampleSetRecognizer : ISetRecognizer
{
    public static readonly SetRecognition Recognition = new(
        [
            new RecognizedSet("10001", "Sample Space Shuttle", 0.92),
            new RecognizedSet("99999", "Set inesistente", 0.4),
            new RecognizedSet("10001-1", "Sample Space Shuttle", 0.3),
            new RecognizedSet("10003-1", "Sample Race Car", 0.2)
        ],
        "Scatola di un set con uno shuttle spaziale.");

    public Task<Result<SetRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<SetRecognition>>(Recognition);
}
