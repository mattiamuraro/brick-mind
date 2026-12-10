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
public static partial class RunPlaygroundJob
{
    internal const string UnexpectedError =
        "Si è verificato un errore imprevisto mentre il portale lavorava al progetto. Riprova.";

    public sealed partial class Handler(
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
    }
}
