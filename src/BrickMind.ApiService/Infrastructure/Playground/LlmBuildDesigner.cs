using System.ClientModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Playground;

/// <summary>
/// Progettista basato su un modello linguistico raggiunto tramite <see cref="IChatClient"/>
/// (registrato con chiave <see cref="PlaygroundOptions.ConnectionStringName"/>): il modello concreto
/// (Ollama locale, OpenAI, …) dipende solo dalla configurazione.
/// </summary>
public sealed class LlmBuildDesigner(
    [FromKeyedServices(PlaygroundOptions.ConnectionStringName)] IChatClient chatClient,
    IOptions<PlaygroundOptions> options,
    ILogger<LlmBuildDesigner> logger) : IBuildDesigner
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

    internal const string BasePrompt =
        """
        You are the creative assistant of BrickMind, an expert designer of LEGO MOCs (My Own Creations).
        You help the user turn an idea into a model that can really be built with real LEGO parts.
        Always write every user-facing text in Italian.
        Name colors with their Rebrickable color name (e.g. "Red", "Light Bluish Gray", "Reddish Brown").
        Answer only with JSON matching the requested shape, without markdown.
        """;

    internal const string ReplyPrompt =
        """
        You are refining the idea with the user before designing it. Follow the NEXT STEP at the end.
        - "brief": what the user has decided so far, updated with their last message. Fill a field only with
          what the user said or explicitly accepted (a proposal of yours the user agreed to, e.g. "ok", "va bene",
          counts as decided); use null or [] for what is still undecided. Never put your own suggestions in the
          brief before the user accepts them: they go in "message".
          "subject": what to build, in a few words. "size": approximate size, e.g. "alta circa 10 cm" or
          "16 x 16 bottoncini". "colors": main colors (Rebrickable names). "purpose": display or play.
          "style": e.g. realistic, cartoon, micro. "details": specific parts or features the user asked for
          (max 8 short items).
        - "message": short (2-4 sentences) and natural. Do not greet, praise the idea or restate the whole idea:
          the user has already read your previous messages. Start directly with what is new, and never reuse
          the opening of your previous message.
        - Prefer concrete proposals to open questions: instead of "Che colori vuoi?" write "Pensavo a rosso e
          bianco, ti va bene?". At most 2 questions per message, only about what is not in the brief.
        - Purpose, style, part budget or minifigures are optional: ask about them only if they really change
          this model, otherwise choose yourself.
        - Set "readyForDraft" to true when a first draft can be designed, and then tell the user they can
          press "Genera bozza".
        - "title" is a short name for the project (max 60 characters).
        - The engine can only build what the SCENE format below can describe. If the user asks for something it
          cannot represent (moving or working mechanisms, minifigures, transparent parts, curves or details
          smaller than one stud, models larger than 32 x 32 studs), say so clearly in "message" and propose the
          closest buildable approximation. Never promise an exact result you cannot draw.
        - Set "draft" to null.
        - "sketch": a rough 3D sketch of the model as a SCENE (format below), shown to the user as a preview
          of the result. Include it as soon as the main shape and colors are clear (always when "readyForDraft"
          is true), updating the CURRENT 3D SKETCH if there is one. Keep it simple: at most 12 components.
          Set it to null while the idea is still too vague to draw.
        Shape: {"brief":{"subject":"...","size":null,"colors":[],"purpose":null,"style":null,"details":[]},"message":"...","readyForDraft":false,"title":"...","draft":null,"sketch":null}
        """ + SceneSection;

    internal const string RefinePrompt =
        """
        A draft of the model already exists (CURRENT DRAFT below) and the user may ask for changes.
        - If the message asks to change the design, return the complete updated draft in "draft"
          (keep the element ids that do not change) and summarize the changes in "message".
        - If the user only asks a question, answer it in "message" and set "draft" to null.
        - The engine can only build what the SCENE format below can describe. If the user asks for something it
          cannot represent (moving or working mechanisms, minifigures, transparent parts, curves or details
          smaller than one stud, models larger than 32 x 32 studs), say so clearly in "message" and propose the
          closest buildable approximation. Never promise an exact result you cannot draw.
        - "readyForDraft" is always true; "title" is the project name.
        - When you change the draft, return in "sketch" the updated 3D sketch of the model (SCENE, format below),
          starting from the CURRENT 3D SKETCH and changing what the user asked; otherwise set "sketch" to null.
        Draft shape: {"title":"...","summary":"...","elements":[{"id":"body","description":"...","color":"Black"}],"features":["..."],"dimensions":"...","estimatedPartCount":350,"colors":["Red"]}
        - Set "brief" to null.
        Shape: {"brief":null,"message":"...","readyForDraft":true,"title":"...","draft":null,"sketch":null}
        """ + SceneSection;

    internal const string DraftPrompt =
        """
        Design a first draft of the model from the conversation.
        - "summary": 2-4 sentences describing the model.
        - "elements": the design sheet, i.e. every distinct part of the model the user expects (e.g. for a mug:
          body, rim, handle, logo). "id" is a short English identifier (lowercase, no spaces), "description" a
          short Italian description with shape and position, "color" its Rebrickable color.
          Include every part and color the user asked for (see USER DECISIONS, if present).
        - "features": the main design choices and details (max 8 short items). If part of the request can only
          be approximated with the SCENE format, add an item starting with "Approssimazione:" that says how.
        - "dimensions": approximate size in studs and centimeters.
        - "estimatedPartCount": realistic number of parts.
        - "colors": main colors, Rebrickable color names.
        - "sketch": the 3D shape of the draft as a SCENE (format below), shown to the user as a preview of the
          result. Use one component per element, with the element id. Refine the CURRENT 3D SKETCH if there is one.
        Shape: {"title":"...","summary":"...","elements":[{"id":"body","description":"...","color":"Black"}],"features":["..."],"dimensions":"...","estimatedPartCount":350,"colors":["Red"],"sketch":{"approach":"...","base":true,"baseColor":"Green","components":[]}}
        """ + SceneSection;

    /// <summary>
    /// Formato della scena, comune a schizzi e progetto completo: componenti collegati, così il modello
    /// non deve calcolare coordinate (il punto debole dei modelli piccoli).
    /// </summary>
    internal const string SceneFormat =
        """
        SCENE format: describe the model as COMPONENTS and how they attach to each other. A build engine computes
        every position, converts the components into real LEGO bricks and writes the instructions.
        Units: width (left-right, x) and depth (back-front, z) in studs, height in bricks.
        1 stud = 8 mm, 1 brick = 9.6 mm tall. The whole model must fit in 32 x 32 studs and 40 bricks.
        First write "approach" (the plan, max 300 characters): one or two sentences listing the components, their sizes and where they attach.
        Solid components (give each one an "id"):
        - "block": width, depth, height. - "cylinder": vertical, radius, height. - "sphere": radius.
        - "pyramid": width, depth, height, narrows to the top. - "roof": gable roof, width, depth, height,
          "axis" = direction of the ridge ("x" or "z"); for a 45° roof use height = depth / 2 (axis "x").
        - "profile": a flat silhouette drawn with "pixels" (rows of characters, first row on top; one character
          is 1 stud wide and 1 brick tall; "." is empty), extruded by "depth" (default 1). Use it for letters,
          numbers, hearts, stars and animal or vehicle silhouettes. "axis":"x" draws it seen from the side
          (columns from back to front, extruded by "width"); "axis":"y" draws it seen from above (first row at
          the back, extruded by "height"). "palette" gives each character a color, e.g. {"R":"Red","W":"White"};
          without it every character uses "color". Letters: 3 columns x 5 rows each, one empty column between
          them. Every filled character must touch another one directly above or below it (bricks do not hold
          sideways): draw blocky letters. To write on a wall or a sign, prefer a decal with "pixels".
        - "hollow": true empties a block or cylinder leaving walls ("wall": thickness, default 1); "floor": false
          removes the bottom, "openTop": false closes the top. Use it for houses, cups, vases, towers, boxes.
        - Position: the first solid stands on the ground and has "attach": null; place the others with
          "attach":{"to":"<id>","side":"top"|"left"|"right"|"front"|"back","align":"center"|"start"|"end"},
          where <id> is ANOTHER solid declared before it (never the component's own id).
          "top" stacks on the solid; the sides put it next to the solid, standing on the same ground.
          Optional shifts "dx","dy","dz" (studs/bricks).
        Details applied to a solid ("on": its id; "face": "front"|"back"|"left"|"right"|"top"|"around"):
        - "decal": paints the surface (logos, stripes, windows, eyes). "width" and "height" of the area
          (default: the whole face), "elevation": bricks from the bottom of the solid (default: centered),
          "offset": horizontal shift; "pattern": "fill"|"frame"|"cross"|"circle"|"stripes"|"checker".
          "stripes" alternates horizontal rows; "checker" alternates single studs in both directions
          (chessboards, checkered flags, tiles). "face":"around" with "elevation" and "height" paints a band
          all around (rims, stripes).
          With "pixels" (and "palette", as in "profile") the decal is a pixel drawing on the face instead of a
          pattern: writing, flags, faces, eyes, logos, pixel art. On "top" the first row is at the back.
          "." leaves the surface unchanged. At most 32 x 32 characters, never larger than the face.
        - "opening": a door or window cut into the surface (same fields as decal, no color); "pixels" cut a
          shaped opening (arches, round windows).
        - "handle": a C-shaped handle on the "face" side; "height" in bricks, "width" = how far it sticks out.
        - "wheels": four wheels on the sides of a vehicle body; "radius" (default 1).
        Rows of identical parts: "repeat": N makes N copies in a row (columns, fence posts, battlements, a row of
        windows); "repeatAlong": "x" (default), "z", or "y" to stack them; "repeatGap": space between copies
        (studs, bricks along "y"). Decals and openings repeat along their face. Other components attach to the
        whole row.
        Proportions: the subject the user asked for is the main and largest part. Ground, rocks, water or stands
        are low supports (1-4 bricks tall), only a little wider than the subject. Most models fit in 24 x 24 studs.
        To put A on B declare B first and attach A to B with side "top"; use side "bottom" only for parts that
        hang under another solid.
        Rules: nothing may float; a part only one brick thick must rest on something below it. Keep it simple
        and recognizable: the right proportions matter more than small details.
        Colors: Rebrickable names, e.g. White, Black, Red, Blue, Yellow, Green, Dark Green, Tan, Dark Tan,
        Reddish Brown, Light Bluish Gray, Dark Bluish Gray, Dark Red, Dark Blue, Orange, Lime, Medium Azure.
        "base": true adds a base plate under the model; "baseColor" is its color.
        Examples:
        A black mug with a gray rim, a brown handle and a yellow cross logo:
        {"approach":"Hollow cylinder body r4 h8, rim band on the top brick, handle on the right, cross logo in front.",
        "base":true,"baseColor":"Dark Bluish Gray","components":[
        {"id":"body","type":"cylinder","radius":4,"height":8,"color":"Black","hollow":true},
        {"id":"rim","type":"decal","on":"body","face":"around","elevation":7,"height":1,"color":"Light Bluish Gray"},
        {"id":"handle","type":"handle","on":"body","face":"right","height":5,"color":"Reddish Brown"},
        {"id":"logo","type":"decal","on":"body","face":"front","width":5,"height":5,"pattern":"cross","color":"Yellow"}]}
        A white house with a door, a window and a red roof:
        {"approach":"Hollow block 10x8 h4 for the walls, roof 10x8 h4 on top, door in front, window on the right.",
        "base":true,"baseColor":"Green","components":[
        {"id":"walls","type":"block","width":10,"depth":8,"height":4,"color":"White","hollow":true,"floor":false},
        {"id":"roof","type":"roof","width":10,"depth":8,"height":4,"axis":"x","color":"Red","attach":{"to":"walls","side":"top"}},
        {"id":"door","type":"opening","on":"walls","face":"front","width":2,"height":3,"elevation":0},
        {"id":"windows","type":"decal","on":"walls","face":"right","width":2,"height":1,"elevation":2,"color":"Medium Azure"}]}
        A red car with a white cabin and black wheels:
        {"approach":"Body 12x6 h2, cabin 6x6 h3 on top, windows band around the cabin, wheels on the body.",
        "base":false,"components":[
        {"id":"body","type":"block","width":12,"depth":6,"height":2,"color":"Red"},
        {"id":"cabin","type":"block","width":6,"depth":6,"height":3,"color":"White","attach":{"to":"body","side":"top"}},
        {"id":"windows","type":"decal","on":"cabin","face":"around","elevation":1,"height":1,"color":"Black"},
        {"id":"wheels","type":"wheels","on":"body","radius":1}]}
        A lighthouse with red and white stripes and a black lamp room:
        {"approach":"Cylinder tower r3 h12 with stripes, lamp cylinder r2 h2 on top, cone roof on it.",
        "base":true,"baseColor":"Tan","components":[
        {"id":"tower","type":"cylinder","radius":3,"height":12,"color":"White"},
        {"id":"stripes","type":"decal","on":"tower","face":"around","pattern":"stripes","color":"Red"},
        {"id":"lamp","type":"cylinder","radius":2,"height":2,"color":"Black","attach":{"to":"tower","side":"top"}},
        {"id":"top","type":"pyramid","width":4,"depth":4,"height":2,"color":"Red","attach":{"to":"lamp","side":"top"}}]}
        A black and white 8x8 chessboard:
        {"approach":"White block 8x8 h1, black checker pattern painted on its top.",
        "base":true,"baseColor":"Black","components":[
        {"id":"board","type":"block","width":8,"depth":8,"height":1,"color":"White"},
        {"id":"squares","type":"decal","on":"board","face":"top","pattern":"checker","color":"Black"}]}
        A white shop with a row of three windows and the red letters "BAR" on the roof:
        {"approach":"Hollow walls 13x6 h5 closed on top, row of 3 windows in front, letters BAR (profile 11x5) on top.",
        "base":true,"baseColor":"Light Bluish Gray","components":[
        {"id":"walls","type":"block","width":13,"depth":6,"height":5,"color":"White","hollow":true,"floor":false,"openTop":false},
        {"id":"windows","type":"decal","on":"walls","face":"front","width":2,"height":2,"elevation":1,"color":"Medium Azure","repeat":3,"repeatGap":2},
        {"id":"sign","type":"profile","color":"Red","attach":{"to":"walls","side":"top"},"pixels":["###.###.###","#.#.#.#.#.#","###.###.###","#.#.#.#.##.","###.#.#.#.#"]}]}
        """;

    /// <summary>Formato della scena in coda alle istruzioni di un compito.</summary>
    private const string SceneSection = "\n" + SceneFormat;

    internal const string BuildPrompt =
        """
        Turn the approved draft (CURRENT DRAFT below) into a 3D model, taking the conversation into account.
        Describe the model as a SCENE of components (format below).
        - Use one component for every element of the draft, with the same "id" and color: the result must
          contain everything the user approved. Add the details that make the model recognizable.
        - If a CURRENT 3D SKETCH is present the user approved it as a preview of the result: keep its overall
          shape, proportions and colors, and refine it with more detail.
        - If AVAILABLE PARTS are listed, the engine uses only those: pick colors and a size the user owns enough bricks for.
        "description": 2-4 sentences; if something the user asked is approximated, say so honestly.
        "difficulty" is one of "Facile", "Media", "Difficile".
        Shape: {"title":"...","description":"...","difficulty":"Facile","scene":{"approach":"...","base":true,"baseColor":"Green","components":[...]}}
        """ + SceneSection;

    /// <summary>
    /// Richieste finali per bozza e progetto. La conversazione di solito termina con un messaggio del portale
    /// e i server compatibili OpenAI (Ollama/llama.cpp) tratterebbero quel messaggio come una risposta da
    /// continuare, incompatibile con la risposta strutturata: la richiesta deve arrivare come ultimo messaggio utente.
    /// </summary>
    internal const string DraftRequest = "Generate the draft now, following the instructions.";

    internal const string BuildRequest = "Generate the complete model now, following the instructions.";

    internal const string OwnedPartsPrompt =
        """
        IMPORTANT: the user wants to use ONLY parts they already own. Never use parts or colors that are not
        in the AVAILABLE PARTS list and never exceed the available quantities. Design within these limits.
        AVAILABLE PARTS (partNumber | color | quantity | name):
        """;

    /// <summary>Intestazione del riepilogo delle decisioni dell'utente nel prompt di sistema.</summary>
    internal const string BriefHeading =
        "USER DECISIONS (already decided: do not ask about them again, change them only if the user does):";

    /// <summary>Prossimo passo dell'ideazione, in fondo al prompt di sistema: è ciò che il modello legge per ultimo.</summary>
    internal const string ClarifyingStep =
        """
        NEXT STEP: still open: {0}. The user's last message may already answer some of them: check it first.
        Ask only about what is still open, at most 2 questions, each with a concrete proposal the user can
        simply confirm. Do not ask about anything in USER DECISIONS.
        """;

    internal const string EssentialsKnownStep =
        """
        NEXT STEP: subject, size and colors are decided. Do not ask new questions. If the last message adds or
        changes something, acknowledge it in one sentence and update the brief. Set "readyForDraft" to true and
        invite the user to press "Genera bozza"; you may suggest at most one optional improvement.
        """;

    internal const string WrapUpStep =
        """
        NEXT STEP: the conversation has gone on for a while. Do not ask more questions. Summarize in one or two
        sentences what you understood, choose reasonable values yourself for what is still open ({0}) and say
        which ones you chose. Set "readyForDraft" to true and invite the user to press "Genera bozza" or to
        correct your choices.
        """;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly PlaygroundOptions _options = options.Value;

    public async Task<Result<DesignerReply>> ReplyAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        var refining = request.CurrentDraft is not null;
        var payload = await AskAsync<ReplyPayload>(
            request,
            refining ? RefinePrompt : ReplyPrompt,
            finalRequest: null,
            "designer_reply",
            refining ? null : NextStep(request, _options),
            temperature: 0.7f,
            maxOutputTokens: 3000,
            cancellationToken);
        if (payload.IsFailure)
        {
            return payload.Error;
        }

        var reply = payload.Value;
        if (string.IsNullOrWhiteSpace(reply.Message))
        {
            return DesignerErrors.InvalidResponse;
        }

        // Fuori dal raffinamento il modello non deve produrre bozze: la bozza si genera su richiesta.
        var draft = refining && reply.Draft is not null
            ? Normalize(reply.Draft, request.CurrentDraft!.Title)
            : null;

        // Durante il raffinamento lo schizzo conta solo se accompagna una bozza modificata.
        var sketch = refining && draft is null ? null : NormalizeSketch(reply.Sketch ?? reply.Draft?.Sketch);

        return new DesignerReply(
            reply.Message.Trim(),
            refining || reply.ReadyForDraft == true,
            Clean(reply.Title),
            draft,
            sketch,
            refining ? null : Normalize(reply.Brief));
    }

    public async Task<Result<DraftProposal>> DraftAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        var payload = await AskAsync<DraftPayload>(
            request, DraftPrompt, DraftRequest, "design_draft", nextStep: null, temperature: 0.7f, maxOutputTokens: 3000, cancellationToken);
        if (payload.IsFailure)
        {
            return payload.Error;
        }

        var draft = Normalize(payload.Value, request.CurrentDraft?.Title ?? FallbackTitle);
        return draft is null
            ? DesignerErrors.InvalidResponse
            : new DraftProposal(draft, NormalizeSketch(payload.Value.Sketch));
    }

    public async Task<Result<DesignedModel>> BuildAsync(DesignRequest request, CancellationToken cancellationToken)
    {
        var payload = await AskAsync<BuildPayload>(
            request,
            BuildPrompt,
            BuildRequest,
            "build_plan",
            nextStep: null,
            temperature: 0.3f,
            maxOutputTokens: _options.MaxBuildOutputTokens,
            cancellationToken);
        if (payload.IsFailure)
        {
            return payload.Error;
        }

        var model = Normalize(payload.Value, request.CurrentDraft?.Title ?? FallbackTitle);
        return model is null ? DesignerErrors.InvalidResponse : model;
    }

    private async Task<Result<T>> AskAsync<T>(
        DesignRequest request,
        string taskPrompt,
        string? finalRequest,
        string schemaName,
        string? nextStep,
        float temperature,
        int maxOutputTokens,
        CancellationToken cancellationToken)
        where T : class
    {
        var messages = BuildMessages(request, taskPrompt, _options, finalRequest, nextStep);
        var chatOptions = new ChatOptions
        {
            Temperature = temperature,
            MaxOutputTokens = maxOutputTokens,
            ResponseFormat = ChatResponseFormat.ForJsonSchema(ResponseSchema<T>(), schemaName)
        };

        string text;
        ChatFinishReason? finishReason;
        var started = TimeProvider.System.GetTimestamp();
        try
        {
            var response = await chatClient.GetResponseAsync(messages, chatOptions, cancellationToken);
            text = response.Text;
            finishReason = response.FinishReason;
            logger.LogInformation(
                "Risposta del modello del Playground ({Schema}) in {ElapsedMs} ms: {InputTokens} token in ingresso, {OutputTokens} in uscita, fine: {FinishReason}",
                schemaName,
                (long)TimeProvider.System.GetElapsedTime(started).TotalMilliseconds,
                response.Usage?.InputTokenCount,
                response.Usage?.OutputTokenCount,
                finishReason);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Il modello del Playground non ha risposto entro {Timeout}", _options.Timeout);
            return DesignerErrors.TimedOut;
        }
        catch (Exception ex) when (ex is HttpRequestException or ClientResultException
                                       && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Il modello del Playground non è raggiungibile");
            return DesignerErrors.Unavailable;
        }

        var payload = Parse<T>(text);
        if (payload is null)
        {
            logger.LogWarning(
                "Risposta del modello del Playground ({Schema}) non interpretabile, {Length} caratteri, fine: {FinishReason}. Inizio: {Start} … Fine: {End}",
                schemaName,
                text.Length,
                finishReason,
                Excerpt(text, fromEnd: false),
                Excerpt(text, fromEnd: true));
            return DesignerErrors.InvalidResponse;
        }

        if (finishReason == ChatFinishReason.Length)
        {
            // Il modello ha raggiunto il limite di token (spesso ripetendo un testo): è stata recuperata la parte completa.
            logger.LogWarning(
                "Risposta del modello del Playground ({Schema}) interrotta al limite di {MaxTokens} token: usata la parte completa. Fine: {End}",
                schemaName,
                maxOutputTokens,
                Excerpt(text, fromEnd: true));
        }

        return payload;
    }

    /// <summary>Caratteri di una risposta riportati nei log (inizio e fine): le risposte intere sono troppo lunghe.</summary>
    internal const int LogExcerptLength = 500;

    internal static string Excerpt(string text, bool fromEnd) =>
        text.Length <= LogExcerptLength ? text : fromEnd ? text[^LogExcerptLength..] : text[..LogExcerptLength];

    /// <param name="finalRequest">
    /// Richiesta aggiunta come ultimo messaggio utente se la conversazione termina con un messaggio del portale.
    /// </param>
    /// <param name="nextStep">Prossimo passo dell'ideazione (<see cref="NextStep"/>), in fondo al prompt di sistema.</param>
    internal static List<ChatMessage> BuildMessages(
        DesignRequest request,
        string taskPrompt,
        PlaygroundOptions options,
        string? finalRequest = null,
        string? nextStep = null)
    {
        var system = new StringBuilder(BasePrompt).AppendLine().AppendLine(taskPrompt);

        if (request.CurrentDraft is not null)
        {
            system.AppendLine().AppendLine("CURRENT DRAFT:").AppendLine(DesignJson.Serialize(request.CurrentDraft));
        }

        if (request.Sketch is not null)
        {
            system.AppendLine().AppendLine("CURRENT 3D SKETCH:").AppendLine(PromptSketch(request.Sketch));
        }

        if (request.AvailableParts is not null)
        {
            system.AppendLine().AppendLine(OwnedPartsPrompt);
            var lines = request.AvailableParts.Take(Math.Max(0, options.MaxInventoryLines)).ToList();
            foreach (var part in lines)
            {
                system.Append(part.PartNumber).Append(" | ").Append(part.ColorName).Append(" | ")
                    .Append(part.Quantity).Append(" | ").AppendLine(part.Name);
            }

            if (lines.Count == 0)
            {
                system.AppendLine("(the user's collection has no parts yet)");
            }
        }

        if (request.CurrentDraft is null && request.Brief is { IsEmpty: false } brief)
        {
            system.AppendLine().AppendLine(BriefHeading).Append(PromptBrief(brief));
        }

        if (!string.IsNullOrWhiteSpace(nextStep))
        {
            system.AppendLine().AppendLine(nextStep.Trim());
        }

        List<ChatMessage> messages = [new(ChatRole.System, system.ToString().TrimEnd())];
        messages.AddRange(request.Conversation
            .TakeLast(Math.Max(1, options.MaxHistoryMessages))
            .Select(m => new ChatMessage(
                m.Role == PlaygroundMessageRole.User ? ChatRole.User : ChatRole.Assistant,
                m.Content)));

        if (!string.IsNullOrWhiteSpace(request.Feedback))
        {
            messages.Add(new ChatMessage(ChatRole.User, request.Feedback));
        }
        else if (finalRequest is not null && messages[^1].Role != ChatRole.User)
        {
            messages.Add(new ChatMessage(ChatRole.User, finalRequest));
        }

        return messages;
    }

    /// <summary>
    /// Prossimo passo dell'ideazione, secondo la fase della conversazione: chiedere solo ciò che manca,
    /// smettere di fare domande quando l'essenziale è deciso, oppure concludere con valori predefiniti.
    /// </summary>
    internal static string NextStep(DesignRequest request, PlaygroundOptions options)
    {
        var brief = request.Brief ?? new DesignBrief();
        var open = string.Join(", ", brief.MissingEssentials);
        return Ideation.Stage(brief, request.UserMessages, options.WrapUpAfterUserMessages) switch
        {
            IdeationStage.EssentialsKnown => EssentialsKnownStep,
            IdeationStage.WrapUp => string.Format(System.Globalization.CultureInfo.InvariantCulture, WrapUpStep, open),
            _ => string.Format(System.Globalization.CultureInfo.InvariantCulture, ClarifyingStep, open)
        };
    }

    /// <summary>Riepilogo compatto per il prompt: solo ciò che è deciso.</summary>
    internal static string PromptBrief(DesignBrief brief)
    {
        var text = new StringBuilder();
        Line("subject", brief.Subject);
        Line("size", brief.Size);
        Line("colors", brief.Colors is { Count: > 0 } colors ? string.Join(", ", colors) : null);
        Line("purpose", brief.Purpose);
        Line("style", brief.Style);
        Line("details", brief.Details is { Count: > 0 } details ? string.Join("; ", details) : null);
        return text.ToString();

        void Line(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                text.Append("- ").Append(name).Append(": ").AppendLine(value.Trim());
            }
        }
    }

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

    private static readonly IReadOnlyDictionary<string, object> ComponentDefaults = new Dictionary<string, object>
    {
        ["hollow"] = false, ["wall"] = 1, ["floor"] = true, ["openTop"] = true, ["x"] = 0, ["y"] = 0, ["z"] = 0,
        ["pattern"] = "fill", ["offset"] = 0, ["repeat"] = 1
    };

    private static readonly IReadOnlyDictionary<string, object> AttachDefaults = new Dictionary<string, object>
    {
        ["side"] = "top", ["align"] = "center", ["dx"] = 0, ["dy"] = 0, ["dz"] = 0
    };

    /// <summary>
    /// Schizzo corrente come lo vede il modello: solo i campi con un valore utile, come negli esempi del prompt.
    /// Con tutti i campi (anche i predefiniti) il modello li ricopiava e ne ereditava i valori sbagliati.
    /// </summary>
    internal static string PromptSketch(BuildScene sketch)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(DesignJson.Serialize(sketch))!.AsObject();
        if (json["shapes"] is System.Text.Json.Nodes.JsonArray { Count: 0 })
        {
            json.Remove("shapes");
        }

        Compact(json, new Dictionary<string, object>());

        foreach (var component in (json["components"] as System.Text.Json.Nodes.JsonArray ?? []).OfType<System.Text.Json.Nodes.JsonObject>())
        {
            if (component["hollow"]?.GetValue<bool>() != true)
            {
                // Pareti, fondo e coperchio contano solo per i solidi cavi.
                component.Remove("wall");
                component.Remove("floor");
                component.Remove("openTop");
            }

            Compact(component, ComponentDefaults);
            if (component["attach"] is System.Text.Json.Nodes.JsonObject attach)
            {
                Compact(attach, AttachDefaults);
            }
        }

        return json.ToJsonString();
    }

    private static void Compact(System.Text.Json.Nodes.JsonObject json, IReadOnlyDictionary<string, object> defaults)
    {
        foreach (var (name, value) in json.ToList())
        {
            var isDefault = value is null
                || (defaults.TryGetValue(name, out var fallback) && value is System.Text.Json.Nodes.JsonValue v
                    && JsonSerializer.Serialize(fallback) == v.ToJsonString());
            if (isDefault)
            {
                json.Remove(name);
            }
        }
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
