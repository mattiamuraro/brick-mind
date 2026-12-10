using BrickMind.ApiService.Domain.Playground;

namespace BrickMind.ApiService.Infrastructure.Playground;

// Riduzione delle risposte del modello a valori ammessi dal motore.
public sealed partial class LlmBuildDesigner
{
    internal const string FallbackTitle = "Nuova costruzione";

    internal const int MaxListItems = 12;

    /// <summary>Solidi massimi di una scena (lo stesso limite del motore).</summary>
    internal const int MaxSceneShapes = 300;

    /// <summary>Solidi massimi di uno schizzo (anteprima): deve restare semplice e veloce da generare.</summary>
    internal const int MaxSketchShapes = 40;

    internal static readonly IReadOnlySet<string> ShapeTypes =
        new HashSet<string>(["box", "cylinder", "sphere", "pyramid", "roof"]);

    /// <summary>Tipi di componente del motore, con i sinonimi che i modelli usano spesso.</summary>
    internal static readonly IReadOnlyDictionary<string, string> ComponentTypes = new Dictionary<string, string>
    {
        ["block"] = "block", ["box"] = "block", ["cube"] = "block", ["wall"] = "block",
        ["cylinder"] = "cylinder", ["tube"] = "cylinder",
        ["sphere"] = "sphere", ["ball"] = "sphere", ["dome"] = "sphere",
        ["pyramid"] = "pyramid", ["cone"] = "pyramid",
        ["roof"] = "roof",
        ["profile"] = "profile", ["silhouette"] = "profile", ["letters"] = "profile", ["text"] = "profile",
        ["handle"] = "handle",
        ["wheels"] = "wheels", ["wheel"] = "wheels",
        ["decal"] = "decal", ["paint"] = "decal", ["logo"] = "decal", ["stripe"] = "decal", ["stripes"] = "decal",
        ["pixels"] = "decal", ["mosaic"] = "decal",
        ["opening"] = "opening", ["door"] = "opening", ["window"] = "opening", ["hole"] = "opening"
    };

    private static readonly IReadOnlySet<string> Faces =
        new HashSet<string>(["front", "back", "left", "right", "top", "around"]);

    private static readonly IReadOnlySet<string> Sides =
        new HashSet<string>(["top", "bottom", "left", "right", "front", "back"]);

    private static readonly IReadOnlySet<string> Patterns =
        new HashSet<string>(["fill", "frame", "cross", "circle", "stripes", "checker"]);

    /// <summary>Riepilogo della risposta, ripulito; <c>null</c> se il modello non ha deciso nulla.</summary>
    internal static DesignBrief? Normalize(BriefPayload? payload)
    {
        if (payload is null)
        {
            return null;
        }

        var brief = new DesignBrief(
            Clean(payload.Subject),
            Clean(payload.Size),
            CleanList(payload.Colors).Take(DesignBrief.MaxListItems).ToList(),
            Clean(payload.Purpose),
            Clean(payload.Style),
            CleanList(payload.Details).Take(DesignBrief.MaxListItems).ToList());
        return brief.IsEmpty ? null : brief;
    }

    internal static DesignDraft? Normalize(DraftPayload payload, string fallbackTitle)
    {
        if (string.IsNullOrWhiteSpace(payload.Summary))
        {
            return null;
        }

        var elements = (payload.Elements ?? [])
            .Select(e => Id(e?.Id) is { } id
                ? new DesignElement(id, Clean(e!.Description) ?? id, Clean(e.Color))
                : null)
            .OfType<DesignElement>()
            .DistinctBy(e => e.Id)
            .Take(MaxListItems)
            .ToList();

        return new DesignDraft(
            Clean(payload.Title) ?? fallbackTitle,
            payload.Summary.Trim(),
            CleanList(payload.Features),
            Clean(payload.Dimensions),
            Math.Clamp(payload.EstimatedPartCount ?? 0, 0, 100_000),
            CleanList(payload.Colors),
            elements.Count > 0 ? elements : null);
    }

    internal static DesignedModel? Normalize(BuildPayload payload, string fallbackTitle)
    {
        var scene = Normalize(payload.Scene, MaxSceneShapes);
        return scene is null
            ? null
            : new DesignedModel(
                Clean(payload.Title) ?? fallbackTitle,
                Clean(payload.Description) ?? string.Empty,
                Clean(payload.Difficulty),
                scene);
    }

    /// <summary>Schizzo dell'anteprima; <c>null</c> se assente o senza solidi validi.</summary>
    internal static BuildScene? NormalizeSketch(ScenePayload? payload) => Normalize(payload, MaxSketchShapes);

    private static BuildScene? Normalize(ScenePayload? payload, int maxShapes)
    {
        var components = ResolveReferences(ComponentsOf(payload)
            .Select(Normalize)
            .OfType<SceneComponent>()
            .Take(maxShapes)
            .ToList());
        // Il prompt descrive solo i componenti: se ci sono, i solidi assoluti ("shapes", formato precedente) sono
        // avanzi che il modello compila per riempire lo schema, spesso doppioni fuori posto che ingrandiscono il modello.
        var shapes = components.Any(c => SolidComponents.Contains(c.Type))
            ? []
            : (payload?.Shapes ?? [])
                .Select(Normalize)
                .OfType<SceneShape>()
                .Take(maxShapes - components.Count)
                .ToList();

        if (shapes.Count == 0 && components.All(c => !SolidComponents.Contains(c.Type)))
        {
            return null;
        }

        return new BuildScene(
            shapes,
            payload!.Base ?? true,
            Clean(payload.BaseColor),
            components.Count > 0 ? components : null);
    }

    /// <summary>
    /// Riferimenti impossibili tolti prima del motore. I modelli piccoli compilano spesso "attach" anche sul
    /// primo solido, agganciandolo a sé stesso o a un id inesistente: il motore
    /// scarterebbe il componente e con lui, spesso, tutta la costruzione. Senza aggancio il solido sta a terra;
    /// senza "on" una decorazione va sul solido che la precede.
    /// </summary>
    internal static List<SceneComponent> ResolveReferences(List<SceneComponent> components)
    {
        var solids = components
            .Where(c => c.Id is not null && SolidComponents.Contains(c.Type))
            .Select(c => c.Id!)
            .ToHashSet();

        var resolved = components
            .Select(c => SolidComponents.Contains(c.Type)
                // Sui solidi "on" e "face" non hanno effetto: sono avanzi da non riproporre al modello.
                ? c with
                {
                    Attach = c.Attach is { } attach && attach.To != c.Id && solids.Contains(attach.To) ? attach : null,
                    On = null,
                    Face = null
                }
                // Sui dettagli "attach" vale come "on" (il solido a cui appartengono).
                : c with { Attach = null, On = new[] { c.On, c.Attach?.To }.FirstOrDefault(r => r is not null && r != c.Id && solids.Contains(r)) })
            .ToList();
        return PlaceUnderneath(resolved.Select(SmallSideSolidToDecal).ToList());
    }

    /// <summary>Lato massimo (bottoncini o mattoncini) di un "dettaglio" solido trasformato in decorazione.</summary>
    private const double MaxSideDetail = 2;

    /// <summary>
    /// Un pezzetto solido attaccato al fianco di un altro con un'altezza ("elevation") è un dettaglio sulla
    /// parete (la lampada del faro, un occhio, una finestra): come solido resterebbe sospeso a lato e il motore lo
    /// toglierebbe. Diventa una decorazione di quel colore sulla stessa faccia e alla stessa altezza.
    /// </summary>
    private static SceneComponent SmallSideSolidToDecal(SceneComponent c) =>
        SolidComponents.Contains(c.Type) && c.Type != "profile"
        && c.Attach is { Side: "front" or "back" or "left" or "right" } attach
        && c.Elevation is > 0
        && new[] { c.Width, c.Depth, c.Height, c.Radius * 2 }.All(size => size is null or <= MaxSideDetail)
            ? c with
            {
                Type = "decal",
                On = attach.To,
                Face = attach.Side,
                Width = c.Width ?? c.Radius * 2,
                Height = c.Height ?? c.Radius * 2,
                Attach = null,
                Hollow = false
            }
            : c;

    /// <summary>
    /// "A sotto B" quando B poggia sopra C: i modelli piccoli lo scrivono per dire "A è la base di B" (es. la base
    /// rossa del faro), ma alla lettera A finirebbe dentro C. Si intende C, poi A, poi B, uno sopra l'altro.
    /// </summary>
    private static List<SceneComponent> PlaceUnderneath(List<SceneComponent> components)
    {
        for (var i = 0; i < components.Count; i++)
        {
            var under = components[i];
            if (under.Id is null || under.Attach is not { Side: "bottom" } attach)
            {
                continue;
            }

            var j = components.FindIndex(c => c.Id == attach.To);
            if (j < 0 || components[j].Attach is not { Side: "top" } support || support.To == under.Id)
            {
                continue;
            }

            components[i] = under with { Attach = support with { Dx = 0, Dy = 0, Dz = 0, Align = attach.Align } };
            components[j] = components[j] with { Attach = new ComponentAttach(under.Id) };
        }

        return components;
    }

    private static readonly IReadOnlySet<string> SolidComponents =
        new HashSet<string>(["block", "cylinder", "sphere", "pyramid", "roof", "profile"]);

    /// <summary>Righe e colonne massime di un disegno a griglia; copie massime di un componente ripetuto.</summary>
    internal const int MaxPixels = 32;

    internal const int MaxRepeat = 16;

    /// <summary>
    /// Componente con valori ammessi dal motore: tipi sconosciuti scartati, enumerazioni non valide riportate
    /// al valore predefinito, id e riferimenti in minuscolo (così combaciano anche se il modello varia le maiuscole).
    /// </summary>
    private static SceneComponent? Normalize(ComponentPayload? component)
    {
        var raw = Clean(component?.Type)?.ToLowerInvariant();
        if (raw is null || !ComponentTypes.TryGetValue(raw, out var type))
        {
            return null;
        }

        var c = component!;
        var axis = Clean(c.Axis)?.ToLowerInvariant();
        var face = Clean(c.Face)?.ToLowerInvariant();
        var pattern = Clean(c.Pattern)?.ToLowerInvariant();
        var attach = Id(c.Attach?.To) is { } to
            ? new ComponentAttach(
                to,
                Clean(c.Attach!.Side)?.ToLowerInvariant() is { } side && Sides.Contains(side) ? side : "top",
                Clean(c.Attach.Align)?.ToLowerInvariant() is "start" or "end" ? c.Attach.Align!.Trim().ToLowerInvariant() : "center",
                c.Attach.Dx ?? 0,
                c.Attach.Dy ?? 0,
                c.Attach.Dz ?? 0)
            : null;

        return new SceneComponent(
            type,
            Id(c.Id),
            Clean(c.Color),
            c.Width,
            c.Depth,
            c.Height,
            c.Radius,
            axis is "x" or "z" || (axis is "y" && type == "profile") ? axis : null,
            c.Slopes,
            c.Hollow ?? false,
            Math.Clamp(c.Wall ?? 1, 1, 8),
            c.Floor ?? true,
            c.OpenTop ?? true,
            c.X ?? 0,
            c.Y ?? 0,
            c.Z ?? 0,
            attach,
            Id(c.On),
            face is not null && Faces.Contains(face) ? face : null,
            pattern is not null && Patterns.Contains(pattern) ? pattern
                : pattern is "checkerboard" or "checkered" or "chess" or "chessboard" ? "checker" : "fill",
            c.Elevation,
            c.Offset ?? 0,
            Pixels(c.Pixels),
            Palette(c.Palette),
            Math.Clamp(c.Repeat ?? 1, 1, MaxRepeat),
            Clean(c.RepeatAlong)?.ToLowerInvariant() is "x" or "y" or "z" ? c.RepeatAlong!.Trim().ToLowerInvariant() : null,
            c.RepeatGap is { } gap ? Math.Clamp(gap, 0, MaxPixels) : null);
    }

    /// <summary>Righe del disegno a griglia, al massimo <see cref="MaxPixels"/> x <see cref="MaxPixels"/>.</summary>
    private static List<string>? Pixels(IReadOnlyList<string?>? rows)
    {
        var cleaned = (rows ?? [])
            .Select(row => (row ?? "").TrimEnd())
            .Take(MaxPixels)
            .Select(row => row.Length > MaxPixels ? row[..MaxPixels] : row)
            .ToList();
        return cleaned.Any(row => row.Length > 0) ? cleaned : null;
    }

    /// <summary>Legenda del disegno: un carattere per colore (le altre voci sono scartate).</summary>
    private static Dictionary<string, string>? Palette(IReadOnlyDictionary<string, string?>? palette)
    {
        var cleaned = (palette ?? new Dictionary<string, string?>())
            .Where(entry => entry.Key.Length == 1 && Clean(entry.Value) is not null)
            .ToDictionary(entry => entry.Key, entry => Clean(entry.Value)!);
        return cleaned.Count > 0 ? cleaned : null;
    }

    /// <summary>Identificativo di componenti ed elementi: minuscolo, senza spazi.</summary>
    private static string? Id(string? value) =>
        Clean(value)?.ToLowerInvariant().Replace(' ', '_');

    /// <summary>Scarta i solidi senza un tipo noto; il resto (dimensioni, colori) lo verifica il motore.</summary>
    private static SceneShape? Normalize(ShapePayload? shape)
    {
        var type = Clean(shape?.Type)?.ToLowerInvariant();
        if (type is null || !ShapeTypes.Contains(type))
        {
            return null;
        }

        var axis = Clean(shape!.Axis)?.ToLowerInvariant();
        return new SceneShape(
            type,
            shape.X ?? 0,
            shape.Y ?? 0,
            shape.Z ?? 0,
            shape.Width,
            shape.Depth,
            shape.Height,
            shape.Radius,
            axis is "x" or "z" ? axis : null,
            Clean(shape.Color),
            shape.Carve ?? false,
            shape.Slopes);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> CleanList(IEnumerable<string?>? values) =>
        (values ?? [])
            .Select(Clean)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxListItems)
            .ToList();
}
