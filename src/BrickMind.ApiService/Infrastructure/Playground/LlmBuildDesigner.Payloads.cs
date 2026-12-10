using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrickMind.ApiService.Infrastructure.Playground;

// Forme delle risposte attese dal modello (anche schema JSON della richiesta).
public sealed partial class LlmBuildDesigner
{
    // Schema delle risposte: ogni testo libero ha una lunghezza massima, che il server del modello impone durante
    // la generazione. Senza, un modello piccolo può ripetere all'infinito le stesse frasi (succedeva nel "approach")
    // fino al limite di token, e la risposta troncata andava persa.
    // Attenzione: Ollama riordina le proprietà dello schema in ordine alfabetico, ed è in quell'ordine che il
    // modello le scrive.

    // "brief" precede "message" anche nell'ordine alfabetico di Ollama: il modello aggiorna prima ciò che sa e poi
    // scrive il messaggio, che così chiede solo ciò che manca.
    internal sealed record ReplyPayload(
        [property: MaxLength(2000)] string? Message,
        bool? ReadyForDraft,
        [property: MaxLength(80)] string? Title,
        DraftPayload? Draft,
        ScenePayload? Sketch = null,
        BriefPayload? Brief = null);

    internal sealed record BriefPayload(
        [property: MaxLength(120)] string? Subject,
        [property: MaxLength(120)] string? Size,
        IReadOnlyList<string?>? Colors,
        [property: MaxLength(80)] string? Purpose,
        [property: MaxLength(80)] string? Style,
        IReadOnlyList<string?>? Details);

    internal sealed record DraftPayload(
        [property: MaxLength(80)] string? Title,
        [property: MaxLength(800)] string? Summary,
        IReadOnlyList<ElementPayload?>? Elements,
        IReadOnlyList<string?>? Features,
        [property: MaxLength(200)] string? Dimensions,
        int? EstimatedPartCount,
        IReadOnlyList<string?>? Colors,
        ScenePayload? Sketch = null);

    internal sealed record ElementPayload(
        [property: MaxLength(40)] string? Id,
        [property: MaxLength(300)] string? Description,
        [property: MaxLength(40)] string? Color);

    internal sealed record BuildPayload(
        [property: MaxLength(80)] string? Title,
        [property: MaxLength(800)] string? Description,
        [property: MaxLength(20)] string? Difficulty,
        ScenePayload? Scene);

    /// <param name="Plan">
    /// Ragionamento del modello prima dei componenti (migliora le proporzioni): non è usato. Nel JSON si chiama
    /// "approach" perché, con le proprietà in ordine alfabetico, venga scritto prima di "base" e "components".
    /// </param>
    /// <param name="Components">
    /// Componenti come JSON libero: con uno schema per ogni campo il modello li scriveva tutti (una trentina, in
    /// ordine alfabetico, con "type" quasi in fondo) riempiendoli di valori casuali e consumando centinaia di token
    /// per componente. Senza schema segue gli esempi del prompt; i campi sono letti da <see cref="ComponentsOf"/>.
    /// </param>
    internal sealed record ScenePayload(
        [property: JsonPropertyName("approach"), MaxLength(300)] string? Plan,
        bool? Base,
        [property: MaxLength(40)] string? BaseColor,
        IReadOnlyList<JsonElement>? Components,
        IReadOnlyList<ShapePayload?>? Shapes = null);

    internal sealed record AttachPayload(string? To, string? Side, string? Align, double? Dx, double? Dy, double? Dz);

    internal sealed record ComponentPayload(
        string? Id,
        string? Type,
        string? Color,
        double? Width = null,
        double? Depth = null,
        double? Height = null,
        double? Radius = null,
        string? Axis = null,
        bool? Slopes = null,
        bool? Hollow = null,
        int? Wall = null,
        bool? Floor = null,
        bool? OpenTop = null,
        double? X = null,
        double? Y = null,
        double? Z = null,
        AttachPayload? Attach = null,
        string? On = null,
        string? Face = null,
        string? Pattern = null,
        double? Elevation = null,
        double? Offset = null,
        IReadOnlyDictionary<string, string?>? Palette = null,
        IReadOnlyList<string?>? Pixels = null,
        int? Repeat = null,
        string? RepeatAlong = null,
        double? RepeatGap = null);

    internal sealed record ShapePayload(
        string? Type,
        double? X,
        double? Y,
        double? Z,
        double? Width,
        double? Depth,
        double? Height,
        double? Radius,
        string? Axis,
        string? Color,
        bool? Carve,
        bool? Slopes);
}
