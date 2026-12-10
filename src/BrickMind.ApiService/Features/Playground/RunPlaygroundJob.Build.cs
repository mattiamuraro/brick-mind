using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;

namespace BrickMind.ApiService.Features.Playground;

// Progetto completo: forma dal progettista, pezzi reali e passi dal motore di costruzione.
public static partial class RunPlaygroundJob
{
    public sealed partial class Handler
    {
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
}
