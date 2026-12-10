using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

// Servizi in background che eseguono i lavori delle due corsie.
public static partial class RunPlaygroundJob
{
    /// <summary>Risposte e bozze, una alla volta.</summary>
    public sealed class ConversationWorker(
        PlaygroundJobQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<ConversationWorker> logger) : Worker(PlaygroundJobLane.Conversation, queue, scopeFactory, logger);

    /// <summary>Progetti completi, uno alla volta.</summary>
    public sealed class BuildWorker(
        PlaygroundJobQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<BuildWorker> logger) : Worker(PlaygroundJobLane.Build, queue, scopeFactory, logger);

    /// <summary>
    /// Servizio in background di una corsia: esegue i lavori uno alla volta (il modello locale usa tutta la GPU).
    /// All'avvio rimette in coda quelli interrotti da un riavvio.
    /// </summary>
    public abstract class Worker(
        PlaygroundJobLane lane,
        PlaygroundJobQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger logger) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await RecoverAsync(stoppingToken);

            await foreach (var projectId in queue.ReadAllAsync(lane, stoppingToken))
            {
                await RunAsync(projectId, stoppingToken);
                if (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }

        internal async Task RunAsync(Guid projectId, CancellationToken stoppingToken)
        {
            using var job = queue.Start(projectId, stoppingToken, lane);
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<Handler>().HandleAsync(projectId, job.Token);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Arresto del servizio: il lavoro resta "in corso" e riparte al prossimo avvio.
            }
            catch (OperationCanceledException) when (job.Token.IsCancellationRequested)
            {
                logger.LogInformation("Lavoro del progetto {ProjectId} annullato dall'utente", projectId);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lavoro del progetto {ProjectId} interrotto", projectId);
            }
        }

        internal async Task RecoverAsync(CancellationToken cancellationToken)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var builds = lane == PlaygroundJobLane.Build;
                var pending = await dbContext.PlaygroundProjects
                    .Where(p => p.JobState == PlaygroundJobState.Queued || p.JobState == PlaygroundJobState.Running)
                    .Where(p => (p.JobKind == PlaygroundJobKind.Build) == builds)
                    .OrderBy(p => p.JobRequestedAtUtc)
                    .ToListAsync(cancellationToken);
                foreach (var project in pending)
                {
                    project.RequeueJob();
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                foreach (var project in pending)
                {
                    queue.Enqueue(project.Id, project.UserId, project.JobKind);
                }

                if (pending.Count > 0)
                {
                    logger.LogInformation("Ripresi {Count} lavori interrotti ({Lane})", pending.Count, lane);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Database non ancora pronto o migrazioni in corso: i lavori restano in attesa
                // e l'utente può riprovarli.
                logger.LogWarning(ex, "Impossibile riprendere i lavori interrotti ({Lane})", lane);
            }
        }
    }
}
