using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Esegue in background i lavori del portale richiesti dalle altre slice: risposta a un messaggio,
/// bozza e progetto completo. Il modello locale impiega da secondi a minuti, quindi l'utente non aspetta
/// la risposta HTTP: segue lo stato del lavoro, salvato sul progetto insieme all'esito.
/// <para>
/// Progetto completo: il progettista descrive la forma del modello, che deve contenere le parti della scheda
/// della bozza (altrimenti gli si chiede di correggerla); il motore di costruzione la traduce in pezzi reali,
/// verifica che tutto sia incastrato e calcola i passi. Se la forma non è costruibile il progettista riceve
/// i problemi e la corregge; dopo l'ultimo tentativo il motore adatta da solo il modello.
/// </para>
/// </summary>
public static class RunPlaygroundJob
{
    internal const string UnexpectedError =
        "Si è verificato un errore imprevisto mentre il portale lavorava al progetto. Riprova.";

    public sealed class Handler(
        AppDbContext dbContext,
        IBuildDesigner designer,
        IBuildEngine engine,
        PartInventory inventory,
        PlaygroundJobQueue queue,
        IOptions<PlaygroundOptions> options,
        TimeProvider timeProvider,
        ILogger<Handler> logger)
    {
        /// <summary>
        /// Esegue il lavoro richiesto per il progetto, se è ancora in attesa; l'esito è salvato sul progetto.
        /// Se il token viene annullato (arresto del servizio o annullamento dell'utente) non salva nulla.
        /// </summary>
        public async Task<Result> HandleAsync(Guid projectId, CancellationToken cancellationToken)
        {
            var project = await dbContext.PlaygroundProjects
                .Include(p => p.Messages)
                .SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken);
            if (project is null || !project.IsBusy)
            {
                // Eliminato o annullato nel frattempo, o già gestito (la coda può contenere un progetto due volte).
                return Result.Success();
            }

            project.StartJob(timeProvider.GetUtcNow().UtcDateTime);
            if (!await TrySaveAsync(project, cancellationToken))
            {
                return Result.Success();
            }

            queue.NotifyChanged(project.UserId);

            var kind = project.JobKind;
            var regenerating = kind == PlaygroundJobKind.Build && project.IsCompleted;
            var started = timeProvider.GetTimestamp();
            logger.LogInformation(
                "Lavoro {Kind} del progetto {ProjectId} avviato{Regeneration}",
                kind,
                project.Id,
                regenerating ? " (rigenerazione del progetto completo)" : "");
            Result outcome;
            try
            {
                outcome = kind switch
                {
                    PlaygroundJobKind.Reply => await ReplyAsync(project, cancellationToken),
                    PlaygroundJobKind.Draft => await DraftAsync(project, cancellationToken),
                    _ => await BuildAsync(project, cancellationToken)
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Lavoro {Kind} del progetto {ProjectId} non riuscito", kind, project.Id);
                outcome = Result.Failure(Error.Failure("Playground.JobFailed", UnexpectedError));
            }

            var elapsed = timeProvider.GetElapsedTime(started);
            if (outcome.IsSuccess)
            {
                logger.LogInformation(
                    "Lavoro {Kind} del progetto {ProjectId} concluso in {ElapsedSeconds:0.0} s", kind, project.Id, elapsed.TotalSeconds);
            }
            else
            {
                logger.LogWarning(
                    "Lavoro {Kind} del progetto {ProjectId} non riuscito dopo {ElapsedSeconds:0.0} s: {ErrorCode}",
                    kind,
                    project.Id,
                    elapsed.TotalSeconds,
                    outcome.Error.Code);
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            if (outcome.IsFailure)
            {
                // Eventuali modifiche parziali non vanno salvate: si ricarica il progetto e si registra solo l'errore.
                dbContext.ChangeTracker.Clear();
                project = await dbContext.PlaygroundProjects.SingleOrDefaultAsync(p => p.Id == projectId, CancellationToken.None);
                if (project is null || project.JobState != PlaygroundJobState.Running)
                {
                    return Result.Success();
                }

                project.FailJob(outcome.Error.Description, now);
            }
            else if (project.IsBusy)
            {
                // Il progetto completo azzera già il lavoro; risposta e bozza lo chiudono qui.
                project.FinishJob(now);
            }

            // Un annullamento arrivato a lavoro concluso: l'esito non si salva.
            if (cancellationToken.IsCancellationRequested || !await TrySaveAsync(project, CancellationToken.None))
            {
                return Result.Success();
            }

            queue.NotifyChanged(project.UserId, queueAdvanced: true);
            return outcome;
        }

        /// <summary>
        /// Salva le modifiche, a meno che nel frattempo l'utente abbia annullato il lavoro o eliminato
        /// il progetto (lo stato del lavoro è il token di concorrenza).
        /// </summary>
        private async Task<bool> TrySaveAsync(PlaygroundProject project, CancellationToken cancellationToken)
        {
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                logger.LogInformation("Lavoro del progetto {ProjectId} annullato o progetto eliminato", project.Id);
                return false;
            }
        }

        /// <summary>Risposta all'ultimo messaggio: nuove domande, oppure la bozza aggiornata con la modifica richiesta.</summary>
        private async Task<Result> ReplyAsync(PlaygroundProject project, CancellationToken cancellationToken)
        {
            var request = await PlaygroundProjects.CreateRequestAsync(project, inventory, cancellationToken);
            var reply = await designer.ReplyAsync(request, cancellationToken);
            if (reply.IsFailure)
            {
                return Result.Failure(reply.Error);
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            project.AddMessage(PlaygroundMessageRole.Assistant, reply.Value.Message, now);

            // La bozza si può generare quando lo ritiene il portale o quando lo dice il riepilogo (elementi
            // indispensabili decisi, o conversazione abbastanza lunga da usare valori predefiniti): un modello
            // piccolo da solo tende a continuare con le domande.
            var ready = reply.Value.ReadyForDraft;
            if (request.CurrentDraft is null)
            {
                var brief = PlaygroundProjects.ApplyBrief(project, request.Brief, reply.Value.Brief, now);
                ready |= Ideation.Stage(brief, request.UserMessages, options.Value.WrapUpAfterUserMessages)
                         != IdeationStage.Clarifying;
            }

            project.ApplyReply(ready, reply.Value.Title, now);
            PlaygroundProjects.ApplySketch(project, reply.Value.Sketch, now);

            if (reply.Value.Draft is { } draft)
            {
                project.SetDraft(
                    DesignJson.Serialize(draft),
                    draft.Title,
                    draft.EstimatedPartCount,
                    PlaygroundProjects.CoverColor(draft),
                    now);
            }

            return Result.Success();
        }

        /// <summary>Bozza (o nuova bozza da capo) dalla conversazione.</summary>
        private async Task<Result> DraftAsync(PlaygroundProject project, CancellationToken cancellationToken)
        {
            var request = await PlaygroundProjects.CreateRequestAsync(project, inventory, cancellationToken);
            var proposal = await designer.DraftAsync(request, cancellationToken);
            if (proposal.IsFailure)
            {
                return Result.Failure(proposal.Error);
            }

            var draft = proposal.Value.Draft;
            var now = timeProvider.GetUtcNow().UtcDateTime;
            project.SetDraft(
                DesignJson.Serialize(draft),
                draft.Title,
                draft.EstimatedPartCount,
                PlaygroundProjects.CoverColor(draft),
                now);
            PlaygroundProjects.ApplySketch(project, proposal.Value.Sketch, now);
            project.AddMessage(PlaygroundMessageRole.Assistant, DraftAnnouncement(project.DraftVersion, draft), now);
            return Result.Success();
        }

        internal static string DraftAnnouncement(int version, DesignDraft draft) =>
            $"Ecco la bozza n. {version}, «{draft.Title}»: {draft.Summary}\n" +
            "Chiedimi pure modifiche, oppure genera il progetto completo quando ti convince.";

        private async Task<Result> BuildAsync(PlaygroundProject project, CancellationToken cancellationToken)
        {
            var request = await PlaygroundProjects.CreateRequestAsync(project, inventory, cancellationToken);
            var built = await DesignAsync(project.Id, request, cancellationToken);
            if (built.IsFailure)
            {
                return Result.Failure(built.Error);
            }

            var plan = built.Value;
            var now = timeProvider.GetUtcNow().UtcDateTime;
            // Alla rigenerazione di un progetto completato la conversazione è chiusa: si sostituisce solo il progetto.
            if (!project.IsCompleted)
            {
                project.AddMessage(
                    PlaygroundMessageRole.Assistant,
                    $"Il progetto completo è pronto: {plan.Steps.Count} passi e {plan.PartCount} pezzi, tutti verificati. Buona costruzione!",
                    now);
            }

            project.Complete(DesignJson.Serialize(plan), plan.Title, plan.PartCount, PlaygroundProjects.CoverColor(plan), now);
            return Result.Success();
        }

        private async Task<Result<BuildPlan>> DesignAsync(Guid projectId, DesignRequest request, CancellationToken cancellationToken)
        {
            var stock = request.AvailableParts?
                .Select(p => new EngineInventoryItem(p.PartNumber, p.ColorName, p.Quantity))
                .ToList();

            DesignedModel? model = null;
            var attempts = Math.Max(1, options.Value.MaxDesignAttempts);
            for (var attempt = 1; attempt <= attempts; attempt++)
            {
                // Il modello locale fa una cosa alla volta: le risposte in chat, brevi, passano avanti.
                await queue.WaitForConversationAsync(cancellationToken);
                var designed = await designer.BuildAsync(request, cancellationToken);
                if (designed.IsFailure)
                {
                    // Una risposta non valida dopo una scena già ricevuta: si ripara quella.
                    if (model is null || designed.Error != DesignerErrors.InvalidResponse)
                    {
                        return designed.Error;
                    }

                    break;
                }

                model = designed.Value;

                // Prima del motore: la scena deve contenere le parti della scheda approvata dall'utente.
                // All'ultimo tentativo si procede comunque, per non lasciare l'utente senza progetto.
                var mismatches = request.CurrentDraft is { } approved ? DesignChecks.Compare(approved, model.Scene) : [];
                if (mismatches.Count > 0 && attempt < attempts)
                {
                    logger.LogInformation(
                        "Scena del progetto {ProjectId} diversa dalla bozza (tentativo {Attempt}): {Problems}",
                        projectId,
                        attempt,
                        mismatches.Count);
                    request = request with { Feedback = DesignChecks.Feedback(mismatches, model.Scene) };
                    continue;
                }

                var result = await engine.BuildAsync(
                    new EngineBuildRequest(model.Title, model.Scene, stock, BuildEngineModes.Strict), cancellationToken);
                if (result.IsFailure)
                {
                    return result.Error;
                }

                if (result.Value.IsValid)
                {
                    return BuildPlans.Compose(model, result.Value);
                }

                logger.LogInformation(
                    "Scena del progetto {ProjectId} non costruibile (tentativo {Attempt}): {Issues}",
                    projectId,
                    attempt,
                    string.Join(", ", result.Value.Issues.Select(i => i.Code)));
                request = request with { Feedback = BuildPlans.Feedback(result.Value.Issues, model.Scene) };
            }

            var repaired = await engine.BuildAsync(
                new EngineBuildRequest(model!.Title, model.Scene, stock, BuildEngineModes.Repair), cancellationToken);
            if (repaired.IsFailure)
            {
                return repaired.Error;
            }

            if (!repaired.Value.IsValid)
            {
                logger.LogWarning("Il progetto {ProjectId} non è costruibile nemmeno con le correzioni automatiche", projectId);
                return BuildEngineErrors.Unbuildable;
            }

            logger.LogInformation(
                "Progetto {ProjectId} costruito con le correzioni automatiche del motore: {Warnings}",
                projectId,
                string.Join("; ", repaired.Value.Warnings.Select(w => w.Message)));
            return BuildPlans.Compose(model, repaired.Value);
        }
    }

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
