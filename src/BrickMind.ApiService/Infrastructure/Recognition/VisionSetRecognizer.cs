using System.ClientModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using BrickMind.ApiService.Shared;
using Microsoft.Extensions.AI;

namespace BrickMind.ApiService.Infrastructure.Recognition;

/// <summary>
/// Riconoscimento tramite un modello vision multimodale, raggiunto attraverso l'astrazione
/// <see cref="IChatClient"/>: il modello concreto (Ollama locale, OpenAI, …) dipende solo dalla configurazione.
/// </summary>
public sealed class VisionSetRecognizer(IChatClient chatClient, ILogger<VisionSetRecognizer> logger) : ISetRecognizer
{
    internal const string SystemPrompt =
        """
        You are an expert in LEGO sets and their catalog numbers.
        The user sends a photo that may show a LEGO set box, an instruction booklet, or a built model.
        Identify which official LEGO set(s) it shows.
        - If a set number is printed (usually 4 to 7 digits, e.g. on the box front corner or the booklet cover), read it exactly: that is the most reliable evidence.
        - Otherwise use your knowledge of LEGO sets to suggest the most likely set numbers for the model you see.
        - Return at most 3 candidates, ordered from the most to the least likely, with a confidence between 0 and 1.
        - If the photo does not show a LEGO set, return an empty candidates list.
        - "description" is one short sentence, in Italian, describing what you see.
        Answer only with JSON matching this shape:
        {"candidates":[{"setNumber":"75192","name":"Millennium Falcon","confidence":0.9}],"description":"..."}
        """;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<Result<SetRecognition>> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        string mediaType,
        CancellationToken cancellationToken)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User,
            [
                new TextContent("Which LEGO set is this?"),
                new DataContent(image, mediaType)
            ])
        ];

        var options = new ChatOptions
        {
            Temperature = 0,
            MaxOutputTokens = 400,
            ResponseFormat = ChatResponseFormat.ForJsonSchema<Payload>(JsonOptions, "set_recognition")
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
            logger.LogWarning("Risposta del modello di riconoscimento non interpretabile: {Response}", text);
            return RecognitionErrors.InvalidResponse;
        }

        var candidates = (payload.Candidates ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.SetNumber))
            .Select(c => new RecognizedSet(
                c.SetNumber!.Trim(),
                string.IsNullOrWhiteSpace(c.Name) ? null : c.Name.Trim(),
                Math.Clamp(c.Confidence ?? 0, 0, 1)))
            .OrderByDescending(c => c.Confidence)
            .ToList();

        return new SetRecognition(candidates, string.IsNullOrWhiteSpace(payload.Description) ? null : payload.Description.Trim());
    }

    /// <summary>
    /// Interpreta la risposta in modo tollerante: alcuni modelli racchiudono il JSON
    /// in un blocco markdown o aggiungono testo prima/dopo.
    /// </summary>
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

    internal sealed record Payload(IReadOnlyList<PayloadCandidate>? Candidates, string? Description);

    internal sealed record PayloadCandidate(string? SetNumber, string? Name, double? Confidence);
}
