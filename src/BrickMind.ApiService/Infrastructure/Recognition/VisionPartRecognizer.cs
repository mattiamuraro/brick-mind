using System.ClientModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrickMind.ApiService.Shared;
using Microsoft.Extensions.AI;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>
/// Riconoscimento di un pezzo tramite il modello vision (lo stesso dei set): il modello descrive il pezzo con un nome
/// nello stile del catalogo e il colore; la ricerca vera e propria avviene poi nel catalogo locale dei pezzi.
/// </summary>
public sealed class VisionPartRecognizer(IChatClient chatClient, ILogger<VisionPartRecognizer> logger) : IPartRecognizer
{
    /// <summary>
    /// Il modello prima osserva (superficie, griglia dei bottoncini, altezza del lato) e solo dopo propone i nomi:
    /// con i modelli piccoli migliora molto il conteggio dei bottoncini. Il prompt non contiene esempi JSON con misure
    /// concrete, che il modello tende a copiare.
    /// </summary>
    internal const string SystemPrompt =
        """
        You identify LEGO parts from photos, using the Rebrickable catalog names.
        Look at the photo of a single LEGO part and fill in the fields IN ORDER, observing before naming:
        1. "top": "studs" if the top has studs (round knobs), "smooth" if the top is flat without studs, "mixed" if partly.
        2. "studRows" and "studsPerRow": the studs form a grid on top. Count the rows along the short side and the studs in one row along the long side, one by one. A single stud is 1 and 1. For a smooth top, count the size in stud units.
        3. "sideHeight": look at a vertical side wall (ignore the studs) and estimate its height measured in stud spacings (the distance between the centers of two adjacent studs). A brick wall is about 1.2 stud spacings tall; a plate or tile wall is only about 0.4.
        4. "type": "Brick", "Plate", "Tile" (thin and smooth top), "Slope", "Round", "Technic", "Minifig" or "Other".
        5. "candidates": up to 3 catalog names, most likely first, with a confidence between 0 and 1. Use the catalog style "<Type> <rows> x <studs per row>" plus details, e.g. a thin part with 2 rows of 3 studs is "Plate 2 x 3"; a tall part with 1 row of 6 studs is "Brick 1 x 6"; a thin smooth part of 1 x 4 is "Tile 1 x 4". Slopes include the angle, e.g. "Slope 45 <rows> x <studs per row>".
        6. "partNumber": only if a number molded on the part is clearly readable, otherwise null. Never guess it.
        7. "color": the Rebrickable color name (e.g. Red, Blue, Yellow, White, Black, Light Bluish Gray, Dark Bluish Gray, Tan, Reddish Brown, Trans-Clear), null if unclear.
        8. "description": one short sentence in Italian describing the part.
        If the photo does not show a LEGO part, return an empty candidates list and type "Other".
        """;

    /// <summary>Altezza del lato (in passi tra bottoncini) sotto cui il pezzo è sottile: plate o tile (~0,4) e non brick (~1,2).</summary>
    internal const double ThinSideHeight = 1.0;

    /// <summary>Confidenza delle alternative con le stesse misure (brick ↔ plate ↔ tile), rispetto al nome ricavato.</summary>
    internal static readonly double[] AlternativePenalties = [0.6, 0.4];

    /// <summary>Riduzione della confidenza dei nomi proposti liberamente dal modello, se diversi da quello ricavato.</summary>
    internal const double FreeNamePenalty = 0.7;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<Result<PartRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User,
            [
                new TextContent("Which LEGO part is this?"),
                new DataContent(image, mediaType)
            ])
        ];

        var options = new ChatOptions
        {
            Temperature = 0,
            MaxOutputTokens = 400,
            ResponseFormat = ChatResponseFormat.ForJsonSchema<Payload>(JsonOptions, "part_recognition")
        };

        string text;
        try
        {
            var response = await chatClient.GetResponseAsync(messages, options, cancellationToken);
            text = response.Text;
        }
        catch (Exception ex) when (ex is HttpRequestException or ClientResultException or TaskCanceledException
                                       && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Il modello di riconoscimento non è raggiungibile");
            return RecognitionErrors.Unavailable;
        }

        var payload = Parse(text);
        if (payload is null)
        {
            logger.LogWarning("Risposta del modello di riconoscimento dei pezzi non interpretabile: {Response}", text);
            return RecognitionErrors.InvalidResponse;
        }

        logger.LogDebug("Pezzo osservato dal modello: {@Observation}", payload with { Candidates = null });
        return new PartRecognition(ToCandidates(payload), Clean(payload.Color), Clean(payload.Description));
    }

    /// <summary>
    /// Candidati da cercare nel catalogo. Per mattoncini, piastre e tile il nome si ricava dalle osservazioni (tipo,
    /// file × bottoncini, altezza del lato) più che dal nome scelto dal modello: i modelli piccoli contano bene i
    /// bottoncini ma tendono a chiamare "brick" anche le plate. Seguono le alternative con le stesse misure e i nomi
    /// proposti dal modello.
    /// </summary>
    internal static IReadOnlyList<RecognizedPart> ToCandidates(Payload payload)
    {
        var free = (payload.Candidates ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Name) || !string.IsNullOrWhiteSpace(c.PartNumber))
            .Select(c => new RecognizedPart(
                c.Name?.Trim() ?? string.Empty,
                Clean(c.PartNumber),
                Math.Clamp(c.Confidence ?? 0, 0, 1)))
            .OrderByDescending(c => c.Confidence)
            .ToList();

        var derived = DerivedNames(payload);
        if (derived.Count == 0)
        {
            return free;
        }

        var confidence = free.Count > 0 ? Math.Max(free[0].Confidence, 0.5) : 0.8;
        var partNumber = Clean(payload.PartNumber) ?? free.Select(c => c.PartNumber).FirstOrDefault(n => n is not null);
        var result = new List<RecognizedPart> { new(derived[0], partNumber, confidence) };
        for (var i = 1; i < derived.Count; i++)
        {
            result.Add(new RecognizedPart(derived[i], null, confidence * AlternativePenalties[i - 1]));
        }

        foreach (var candidate in free)
        {
            if (!result.Any(r => r.Name.Equals(candidate.Name, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(candidate with { Confidence = candidate.Confidence * FreeNamePenalty });
            }
        }

        return result.OrderByDescending(c => c.Confidence).ToList();
    }

    /// <summary>Nome ricavato dalle osservazioni e alternative con le stesse misure; vuoto per gli altri tipi di pezzo.</summary>
    internal static IReadOnlyList<string> DerivedNames(Payload payload)
    {
        if (payload.StudRows is not > 0 || payload.StudsPerRow is not > 0 || payload.StudRows > 16 || payload.StudsPerRow > 48)
        {
            return [];
        }

        var type = payload.Type?.Trim();
        if (type is not ("Brick" or "Plate" or "Tile"))
        {
            return [];
        }

        var thin = payload.SideHeight is { } height ? height < ThinSideHeight : type != "Brick";
        type = string.Equals(payload.Top, "smooth", StringComparison.OrdinalIgnoreCase) ? "Tile"
            : type == "Tile" ? "Tile"
            : thin ? "Plate" : "Brick";

        var (rows, studs) = (Math.Min(payload.StudRows.Value, payload.StudsPerRow.Value),
            Math.Max(payload.StudRows.Value, payload.StudsPerRow.Value));
        string[] alternatives = type switch
        {
            "Brick" => ["Plate", "Tile"],
            "Plate" => ["Brick", "Tile"],
            _ => ["Plate", "Brick"]
        };

        return [$"{type} {rows} x {studs}", .. alternatives.Select(a => $"{a} {rows} x {studs}")];
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Equals("null", StringComparison.OrdinalIgnoreCase)
            ? null
            : value.Trim();

    /// <summary>Interpreta la risposta in modo tollerante (JSON in un blocco markdown o con testo attorno).</summary>
    internal static Payload? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Payload>(text.AsSpan(start, end - start + 1), JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Risposta del modello. L'ordine delle proprietà è quello in cui il modello le genera (schema JSON): prima le
    /// osservazioni, poi i nomi.
    /// </summary>
    internal sealed record Payload(
        string? Top,
        int? StudRows,
        int? StudsPerRow,
        double? SideHeight,
        string? Type,
        IReadOnlyList<PayloadCandidate>? Candidates,
        string? PartNumber,
        string? Color,
        string? Description);

    internal sealed record PayloadCandidate(string? Name, string? PartNumber, double? Confidence);
}
