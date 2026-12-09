using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.Data.Playground;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Benchmarks;

/// <summary>
/// Banco di prova del progettista con il modello e il motore veri: per ogni richiesta di
/// <c>designer-cases.json</c> genera bozza (con schizzo) e progetto completo come fa il Playground, e scrive
/// un report HTML con le immagini per confrontare modelli e prompt.
/// <para>
/// Non fa parte della suite normale. Richiede Ollama e il motore di costruzione in esecuzione:
/// <c>dotnet test BrickMind.ApiService.Tests --filter TestCategory=Benchmark</c>.
/// Variabili d'ambiente: <c>BRICKMIND_OLLAMA_URL</c> (default http://localhost:11434),
/// <c>BRICKMIND_DESIGNER_MODEL</c> (default qwen3:4b-instruct), <c>BRICKMIND_ENGINE_URL</c>
/// (default http://localhost:8000), <c>BRICKMIND_BENCHMARK_CASES</c> (nomi separati da virgola, facoltativo).
/// </para>
/// </summary>
[Explicit("Richiede Ollama e il motore di costruzione in esecuzione")]
[Category("Benchmark")]
public class DesignerBenchmark
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record BenchmarkCase(string Name, string Request, IReadOnlyList<string> ExpectedColors);

    private sealed record CaseResult(
        BenchmarkCase Case,
        string? Error,
        DesignDraft? Draft,
        string? SketchSvg,
        string? ModelSvg,
        int Attempts,
        bool Repaired,
        int PartCount,
        IReadOnlyList<string> Mismatches,
        IReadOnlyList<string> MissingColors,
        TimeSpan Duration);

    [Test]
    public async Task RunDesignerOnTheBenchmarkCases()
    {
        var ollama = Environment.GetEnvironmentVariable("BRICKMIND_OLLAMA_URL") ?? "http://localhost:11434";
        var model = Environment.GetEnvironmentVariable("BRICKMIND_DESIGNER_MODEL") ?? "qwen3:4b-instruct";
        var engineUrl = Environment.GetEnvironmentVariable("BRICKMIND_ENGINE_URL") ?? "http://localhost:8000";
        await EnsureReachableAsync(new Uri(new Uri(ollama), "api/tags"), "Ollama");
        await EnsureReachableAsync(new Uri(new Uri(engineUrl), "health"), "motore di costruzione");

        var options = new PlaygroundOptions();
        var chat = RecognitionServiceCollectionExtensions.CreateChatClient(
            new VisionModelConnection(new Uri(new Uri(ollama), "v1"), model, null), options.Timeout, "BrickMind.Benchmark");
        var designer = new LlmBuildDesigner(chat, Options.Create(options), NullLogger<LlmBuildDesigner>.Instance);
        var engine = new BuildEngineClient(
            new HttpClient { BaseAddress = new Uri(engineUrl), Timeout = TimeSpan.FromMinutes(2) },
            NullLogger<BuildEngineClient>.Instance);

        var selected = Environment.GetEnvironmentVariable("BRICKMIND_BENCHMARK_CASES")?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var cases = JsonSerializer.Deserialize<List<BenchmarkCase>>(
                await File.ReadAllTextAsync(Path.Combine(TestContext.CurrentContext.TestDirectory, "Benchmarks", "designer-cases.json")),
                JsonOptions)!
            .Where(c => selected is null || selected.Contains(c.Name))
            .ToList();

        var results = new List<CaseResult>();
        foreach (var benchmarkCase in cases)
        {
            var result = await RunAsync(benchmarkCase, designer, engine, options.MaxDesignAttempts);
            results.Add(result);
            await TestContext.Progress.WriteLineAsync(Summary(result));
        }

        var report = WriteReport(model, results);
        await TestContext.Out.WriteLineAsync($"Report: {report}");
        TestContext.AddTestAttachment(report);
    }

    private static async Task<CaseResult> RunAsync(
        BenchmarkCase benchmarkCase,
        IBuildDesigner designer,
        IBuildEngine engine,
        int maxAttempts)
    {
        var watch = Stopwatch.StartNew();
        CaseResult Failed(string error, DesignDraft? draft = null, string? sketch = null) =>
            new(benchmarkCase, error, draft, sketch, null, 0, false, 0, [], [], watch.Elapsed);

        var request = new DesignRequest([new DesignMessage(PlaygroundMessageRole.User, benchmarkCase.Request)], null);
        var proposal = await designer.DraftAsync(request, CancellationToken.None);
        if (proposal.IsFailure)
        {
            return Failed($"Bozza: {proposal.Error.Description}");
        }

        var draft = proposal.Value.Draft;
        string? sketchSvg = null;
        if (proposal.Value.Sketch is { } sketch)
        {
            var preview = await engine.PreviewAsync(new EngineBuildRequest("Schizzo", sketch, null), CancellationToken.None);
            sketchSvg = preview.IsSuccess ? preview.Value : null;
        }

        request = request with
        {
            Conversation = [.. request.Conversation, new DesignMessage(PlaygroundMessageRole.Assistant, draft.Summary)],
            CurrentDraft = draft,
            Sketch = proposal.Value.Sketch
        };

        // Stesso ciclo del Playground: confronto con la scheda, motore rigoroso, correzioni, poi riparazione.
        DesignedModel? designed = null;
        IReadOnlyList<string> mismatches = [];
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var built = await designer.BuildAsync(request, CancellationToken.None);
            if (built.IsFailure)
            {
                if (designed is null)
                {
                    return Failed($"Progetto: {built.Error.Description}", draft, sketchSvg);
                }

                break;
            }

            designed = built.Value;
            mismatches = DesignChecks.Compare(draft, designed.Scene);
            if (mismatches.Count > 0 && attempt < maxAttempts)
            {
                request = request with { Feedback = DesignChecks.Feedback(mismatches, designed.Scene) };
                continue;
            }

            var strict = await engine.BuildAsync(new EngineBuildRequest(designed.Title, designed.Scene, null), CancellationToken.None);
            if (strict.IsFailure)
            {
                return Failed($"Motore: {strict.Error.Description}", draft, sketchSvg);
            }

            if (strict.Value.IsValid)
            {
                return await CompleteAsync(attempt, repaired: false, strict.Value);
            }

            request = request with { Feedback = BuildPlans.Feedback(strict.Value.Issues, designed.Scene) };
        }

        var repairedResult = await engine.BuildAsync(
            new EngineBuildRequest(designed!.Title, designed.Scene, null, BuildEngineModes.Repair), CancellationToken.None);
        return repairedResult.IsSuccess && repairedResult.Value.IsValid
            ? await CompleteAsync(maxAttempts, repaired: true, repairedResult.Value)
            : Failed("Non costruibile nemmeno con le correzioni automatiche", draft, sketchSvg);

        async Task<CaseResult> CompleteAsync(int attempts, bool repaired, EngineBuildResult result)
        {
            var plan = BuildPlans.Compose(designed!, result);
            var image = await engine.RenderAsync(new EngineRenderRequest(plan.Title, plan.Placements!, null), CancellationToken.None);
            var colors = plan.Parts.Select(p => p.ColorName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return new CaseResult(
                benchmarkCase,
                null,
                draft,
                sketchSvg,
                image.IsSuccess ? image.Value : null,
                attempts,
                repaired,
                plan.PartCount,
                mismatches,
                benchmarkCase.ExpectedColors.Where(c => !colors.Contains(c)).ToList(),
                watch.Elapsed);
        }
    }

    private static string Summary(CaseResult r) =>
        r.Error is not null
            ? $"{r.Case.Name}: ERRORE {r.Error}"
            : string.Create(CultureInfo.InvariantCulture,
                $"{r.Case.Name}: {r.PartCount} pezzi, tentativi {r.Attempts}{(r.Repaired ? " (riparato)" : "")}, " +
                $"colori mancanti {r.MissingColors.Count}, difformità dalla bozza {r.Mismatches.Count}, {r.Duration.TotalSeconds:0}s");

    private static string WriteReport(string model, IReadOnlyList<CaseResult> results)
    {
        var directory = Path.Combine(
            TestContext.CurrentContext.WorkDirectory, "benchmark", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);

        var ok = results.Count(r => r.Error is null);
        var firstTry = results.Count(r => r.Error is null && r.Attempts == 1 && !r.Repaired);
        var colorsOk = results.Count(r => r.Error is null && r.MissingColors.Count == 0);

        var html = new StringBuilder();
        html.Append("<!doctype html><html lang=\"it\"><head><meta charset=\"utf-8\"><title>Banco di prova del progettista</title>")
            .Append("<style>body{font-family:sans-serif;margin:2rem}section{border-top:1px solid #ccc;padding:1rem 0}")
            .Append(".images{display:flex;gap:1rem;flex-wrap:wrap}.images div{width:420px}.images svg{max-width:100%;height:auto}")
            .Append(".bad{color:#b00020}</style></head><body>")
            .Append(CultureInfo.InvariantCulture, $"<h1>Banco di prova: {Encode(model)}</h1>")
            .Append(CultureInfo.InvariantCulture,
                $"<p>Costruiti {ok}/{results.Count}, al primo tentativo {firstTry}, con tutti i colori attesi {colorsOk}.</p>");

        foreach (var r in results)
        {
            html.Append("<section>")
                .Append(CultureInfo.InvariantCulture, $"<h2>{Encode(r.Case.Name)}</h2><p><em>{Encode(r.Case.Request)}</em></p>")
                .Append(CultureInfo.InvariantCulture, $"<p>{Encode(Summary(r))}</p>");
            if (r.MissingColors.Count > 0)
            {
                html.Append(CultureInfo.InvariantCulture, $"<p class=\"bad\">Colori mancanti: {Encode(string.Join(", ", r.MissingColors))}</p>");
            }

            foreach (var mismatch in r.Mismatches)
            {
                html.Append(CultureInfo.InvariantCulture, $"<p class=\"bad\">{Encode(mismatch)}</p>");
            }

            if (r.Draft is { } draft)
            {
                html.Append(CultureInfo.InvariantCulture, $"<p>{Encode(draft.Summary)}</p><ul>");
                foreach (var element in draft.Elements ?? [])
                {
                    html.Append(CultureInfo.InvariantCulture,
                        $"<li><strong>{Encode(element.Id)}</strong>: {Encode(element.Description)} ({Encode(element.Color ?? "–")})</li>");
                }

                html.Append("</ul>");
            }

            html.Append("<div class=\"images\">")
                .Append(CultureInfo.InvariantCulture, $"<div><h3>Schizzo della bozza</h3>{r.SketchSvg ?? "<p>nessuno</p>"}</div>")
                .Append(CultureInfo.InvariantCulture, $"<div><h3>Progetto completo</h3>{r.ModelSvg ?? "<p>nessuno</p>"}</div>")
                .Append("</div></section>");
        }

        html.Append("</body></html>");
        var path = Path.Combine(directory, "index.html");
        File.WriteAllText(path, html.ToString());
        return path;
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static async Task EnsureReachableAsync(Uri uri, string name)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            (await client.GetAsync(uri)).EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Assert.Ignore($"{name} non raggiungibile su {uri}: {ex.Message}");
        }
    }
}
