using System.ClientModel;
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
public sealed partial class LlmBuildDesigner(
    [FromKeyedServices(PlaygroundOptions.ConnectionStringName)] IChatClient chatClient,
    IOptions<PlaygroundOptions> options,
    ILogger<LlmBuildDesigner> logger) : IBuildDesigner
{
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
}
