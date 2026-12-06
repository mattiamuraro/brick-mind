using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>Provider <c>Disabled</c>: ogni richiesta fallisce con <see cref="RecognitionErrors.Disabled"/>.</summary>
public sealed class DisabledSetRecognizer : ISetRecognizer
{
    public Task<Result<SetRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken) =>
        Task.FromResult<Result<SetRecognition>>(RecognitionErrors.Disabled);
}
