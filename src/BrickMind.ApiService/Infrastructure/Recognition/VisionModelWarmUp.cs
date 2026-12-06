using Microsoft.Extensions.AI;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>
/// All'avvio invia al modello una richiesta minima per caricarlo in memoria (GPU).
/// Al primo avvio il modello potrebbe essere ancora in download: si riprova per un po'.
/// </summary>
public sealed class VisionModelWarmUp(IChatClient chatClient, TimeProvider timeProvider, ILogger<VisionModelWarmUp> logger)
    : BackgroundService
{
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);
    internal const int MaxAttempts = 40;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await chatClient.GetResponseAsync(
                    "Reply with OK.",
                    new ChatOptions { MaxOutputTokens = 1, Temperature = 0 },
                    stoppingToken);
                logger.LogInformation("Modello di riconoscimento caricato e pronto");
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogInformation(
                    "Modello di riconoscimento non ancora disponibile (tentativo {Attempt}/{MaxAttempts}): {Message}",
                    attempt, MaxAttempts, ex.Message);
            }

            try
            {
                await Task.Delay(RetryDelay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
