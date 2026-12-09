namespace BrickMind.ApiService.Domain.Playground;

/// <summary>
/// Confronta la scena con la scheda della bozza: ogni elemento deve comparire come componente (stesso id)
/// e ogni colore indicato deve essere usato. Così le parti promesse all'utente non si perdono per strada.
/// </summary>
public static class DesignChecks
{
    public static IReadOnlyList<string> Compare(DesignDraft draft, BuildScene scene)
    {
        var elements = draft.Elements ?? [];
        if (elements.Count == 0)
        {
            return [];
        }

        var ids = (scene.Components ?? [])
            .Select(c => c.Id)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var colors = scene.Colors();

        var problems = new List<string>();
        foreach (var element in elements)
        {
            if (!ids.Contains(element.Id))
            {
                problems.Add($"The draft element \"{element.Id}\" ({element.Description}) is missing: add a component with \"id\":\"{element.Id}\".");
            }
            else if (element.Color is { } color && !colors.Contains(color))
            {
                problems.Add($"The draft element \"{element.Id}\" must be {color}, but no component uses that color.");
            }
        }

        return problems;
    }

    /// <summary>Richiesta di correzione per il progettista (in inglese, come i prompt).</summary>
    public static string Feedback(IReadOnlyList<string> problems, BuildScene scene) =>
        "Your scene does not match the approved draft:\n" +
        string.Join('\n', problems.Select(p => "- " + p)) +
        "\nReturn the complete corrected JSON (same shape). Your previous scene was:\n" +
        DesignJson.Serialize(scene);
}
