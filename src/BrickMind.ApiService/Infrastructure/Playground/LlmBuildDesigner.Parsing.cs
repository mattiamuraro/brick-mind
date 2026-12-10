using System.Text.Json;
using Microsoft.Extensions.AI;

namespace BrickMind.ApiService.Infrastructure.Playground;

// Lettura tollerante delle risposte del modello e schema JSON richiesto.
public sealed partial class LlmBuildDesigner
{
    /// <summary>
    /// Interpreta la risposta in modo tollerante: alcuni modelli racchiudono il JSON
    /// in un blocco markdown o aggiungono testo prima/dopo.
    /// </summary>
    internal static T? Parse<T>(string? text)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var start = text.IndexOf('{');
        if (start < 0)
        {
            return null;
        }

        var end = text.LastIndexOf('}');
        if (end > start && TryDeserialize<T>(text[start..(end + 1)]) is { } complete)
        {
            return complete;
        }

        // Risposta interrotta dal limite di token: si tiene la parte completa (spesso la scena è già tutta lì).
        foreach (var candidate in TruncatedJson.Completions(text[start..]))
        {
            if (TryDeserialize<T>(candidate) is { } salvaged)
            {
                return salvaged;
            }
        }

        return null;
    }

    private static T? TryDeserialize<T>(string json)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Proprietà accettate nelle risposte ma tolte dallo schema inviato al modello: "shapes" è il formato
    /// precedente della scena, che il prompt non descrive più. Finché era nello schema il modello lo riempiva
    /// ricopiando i componenti (centinaia di token sprecati e doppioni fuori posto).
    /// </summary>
    private static readonly string[] HiddenProperties = ["shapes"];

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, JsonElement> Schemas = new();

    /// <summary>Schema JSON della risposta attesa, senza le <see cref="HiddenProperties"/>.</summary>
    internal static JsonElement ResponseSchema<T>() =>
        Schemas.GetOrAdd(typeof(T), _ =>
        {
            var schema = System.Text.Json.Nodes.JsonNode.Parse(
                ((ChatResponseFormatJson)ChatResponseFormat.ForJsonSchema<T>(JsonOptions)).Schema!.Value.GetRawText())!;
            Hide(schema);
            return JsonSerializer.SerializeToElement(schema);
        });

    private static void Hide(System.Text.Json.Nodes.JsonNode? node)
    {
        switch (node)
        {
            case System.Text.Json.Nodes.JsonObject obj:
                if (obj["properties"] is System.Text.Json.Nodes.JsonObject properties)
                {
                    foreach (var name in HiddenProperties)
                    {
                        properties.Remove(name);
                    }

                    if (obj["required"] is System.Text.Json.Nodes.JsonArray required)
                    {
                        foreach (var item in required.Where(r => HiddenProperties.Contains(r?.GetValue<string>())).ToList())
                        {
                            required.Remove(item);
                        }
                    }
                }

                foreach (var (_, child) in obj.ToList())
                {
                    Hide(child);
                }

                break;
            case System.Text.Json.Nodes.JsonArray array:
                foreach (var child in array)
                {
                    Hide(child);
                }

                break;
        }
    }

    /// <summary>Massimo di campi scartati da un componente scritto male prima di rinunciarvi.</summary>
    private const int MaxDroppedFields = 5;

    /// <summary>
    /// Componenti della scena letti dal JSON libero: un campo con un tipo sbagliato (es. "attach":"base") viene
    /// scartato invece di far perdere il componente o l'intera risposta.
    /// </summary>
    internal static IEnumerable<ComponentPayload?> ComponentsOf(ScenePayload? payload)
    {
        foreach (var element in payload?.Components ?? [])
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            yield return ReadComponent(System.Text.Json.Nodes.JsonNode.Parse(element.GetRawText())!.AsObject());
        }
    }

    private static ComponentPayload? ReadComponent(System.Text.Json.Nodes.JsonObject json)
    {
        for (var attempt = 0; attempt <= MaxDroppedFields; attempt++)
        {
            try
            {
                return json.Deserialize<ComponentPayload>(JsonOptions);
            }
            catch (JsonException ex) when (FieldOf(ex.Path) is { } field && json.ContainsKey(field))
            {
                json.Remove(field);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Campo di primo livello indicato dal percorso di un errore JSON (es. "$.attach.dx" → "attach").</summary>
    private static string? FieldOf(string? path)
    {
        if (path is null || !path.StartsWith("$.", StringComparison.Ordinal))
        {
            return null;
        }

        var field = path[2..];
        var end = field.IndexOfAny(['.', '[']);
        return end < 0 ? field : field[..end];
    }
}
