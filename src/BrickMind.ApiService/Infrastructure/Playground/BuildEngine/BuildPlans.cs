using System.Globalization;
using System.Text;
using System.Text.Json;
using BrickMind.ApiService.Domain.Playground;

namespace BrickMind.ApiService.Infrastructure.Playground.BuildEngine;

/// <summary>Traduce il risultato del motore nel progetto mostrato all'utente (testi in italiano).</summary>
public static class BuildPlans
{
    /// <summary>Problemi citati nella richiesta di correzione al progettista.</summary>
    internal const int MaxIssuesInFeedback = 8;

    private const double StudMillimeters = 8;
    private const double PlateMillimeters = 3.2;

    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    public static BuildPlan Compose(DesignedModel model, EngineBuildResult result)
    {
        var build = result.Build ?? throw new ArgumentException("Il risultato non contiene un modello.", nameof(result));

        var chunks = build.Steps
            .GroupBy(s => (s.Kind, s.Layer))
            .ToDictionary(g => g.Key, g => g.Select(s => s.Number).Order().ToList());

        var steps = build.Steps
            .OrderBy(s => s.Number)
            .Select(s =>
            {
                var sameGroup = chunks[(s.Kind, s.Layer)];
                var part = sameGroup.Count > 1 ? sameGroup.IndexOf(s.Number) + 1 : 0;
                return new BuildStep(s.Number, StepTitle(s, part), StepInstructions(s), s.Parts.Select(ToPart).ToList());
            })
            .ToList();

        return new BuildPlan(
            model.Title,
            model.Description,
            Dimensions(build.Stats),
            model.Difficulty,
            steps,
            build.Placements
                .Select(p => new BuildPlacement(
                    p.PartNum, p.ColorRgb, p.X, p.Y, p.Z, p.SizeX, p.SizeZ, p.Height, p.Step, p.Shape, p.Facing))
                .ToList(),
            result.Warnings.Select(w => new BuildWarning(w.Code, Localize(w))).ToList(),
            build.Ldraw);
    }

    /// <summary>Richiesta di correzione per il progettista (in inglese, come i prompt).</summary>
    public static string Feedback(IReadOnlyList<EngineProblem> issues, BuildScene scene)
    {
        var text = new StringBuilder(
            "The build engine could not turn your scene into a buildable LEGO model. Problems:");
        text.AppendLine();
        foreach (var issue in issues.Take(MaxIssuesInFeedback))
        {
            text.Append("- ").AppendLine(issue.Message);
        }

        text.AppendLine("Return the complete corrected JSON (same shape), changing only what is needed. Your previous scene was:");
        text.Append(DesignJson.Serialize(scene));
        return text.ToString();
    }

    internal static string Dimensions(EngineStats stats)
    {
        var width = stats.Width * StudMillimeters / 10;
        var depth = stats.Depth * StudMillimeters / 10;
        var height = stats.HeightPlates * PlateMillimeters / 10;
        return string.Create(
            Italian,
            $"{stats.Width} x {stats.Depth} bottoncini ({width:0.#} x {depth:0.#} cm), alto circa {height:0.#} cm");
    }

    internal static string StepTitle(EngineStep step, int part)
    {
        var title = step.Kind switch
        {
            "base" => "Base",
            "attach" => $"Elementi sospesi, strato {step.Layer + 1}",
            _ => $"Strato {step.Layer + 1}"
        };
        return part > 0 ? $"{title} (parte {part})" : title;
    }

    internal static string StepInstructions(EngineStep step)
    {
        var count = step.Parts.Sum(p => p.Quantity);
        return step.Kind switch
        {
            "base" => "Posiziona la base: tutto il modello si monta sopra di essa.",
            "attach" => count == 1
                ? "Aggancia da sotto il pezzo evidenziato: si incastra a quelli già montati sopra di lui."
                : $"Aggancia da sotto i {count} pezzi evidenziati: si incastrano a quelli già montati sopra di loro.",
            _ => count == 1
                ? "Aggiungi il pezzo evidenziato nella posizione mostrata nell'immagine."
                : $"Aggiungi i {count} pezzi evidenziati nelle posizioni mostrate nell'immagine: ognuno si incastra ai pezzi già montati."
        };
    }

    internal static string Localize(EngineProblem warning)
    {
        var count = Number(warning, "count");
        return warning.Code switch
        {
            "color_substituted" when Text(warning, "from") is { } from && Text(warning, "to") is { } to =>
                $"Il colore {from} non esiste per i mattoncini usati: è stato sostituito con {to}.",
            "color_substituted" => $"{count} pezzi hanno un colore diverso da quello progettato perché i tuoi pezzi non bastavano.",
            "floating_removed" => $"Sono state eliminate {count} parti del progetto che non avevano un appoggio.",
            "detached_removed" => $"Sono stati eliminati {count} pezzi che non si sarebbero incastrati al resto del modello.",
            "missing_cells" => $"{count} posizioni sono rimaste vuote perché i tuoi pezzi non bastavano.",
            "base_unavailable" => "Non c'è una piastra base adatta tra i pezzi disponibili: il modello è senza base.",
            "inventory_ignored" => $"{count} tipi di pezzi della tua collezione non sono mattoncini o piastre standard e non sono stati usati.",
            "unknown_base_color" => "Il colore della base non è stato riconosciuto: è stato usato quello predefinito.",
            _ => "Il modello è stato adattato per renderlo costruibile."
        };
    }

    private static BuildPart ToPart(EnginePart part) =>
        new(part.PartNum, part.Name, part.ColorName, part.Quantity, part.ColorRgb);

    private static string? Text(EngineProblem problem, string key) =>
        problem.Details?.GetValueOrDefault(key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int Number(EngineProblem problem, string key) =>
        problem.Details?.GetValueOrDefault(key) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var n) ? n : 0;
}
