using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Tests.TestDoubles;

/// <summary>Motore di costruzione programmabile: restituisce in ordine i risultati accodati e registra le richieste.</summary>
public sealed class FakeBuildEngine : IBuildEngine
{
    public const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><title>Faro</title></svg>";

    private static readonly EnginePart Base = new("3020", "Plate 2 x 4", 0, "Black", "05131D", 1);
    private static readonly EnginePart RedBricks = new("3001", "Brick 2 x 4", 4, "Red", "C91A09", 3);
    private static readonly EnginePart RedBrick = RedBricks with { Quantity = 1 };
    private static readonly EnginePart WhiteBricks = new("3003", "Brick 2 x 2", 15, "White", "FFFFFF", 2);

    /// <summary>
    /// Modello valido: base (1 piastra), poi 3 mattoncini rossi e infine un rosso + 2 bianchi.
    /// 7 pezzi in tutto, 3 passi.
    /// </summary>
    public static readonly EngineBuildResult Valid = new(
        "ok",
        [],
        [],
        new EngineBuild(
            [RedBricks with { Quantity = 4 }, WhiteBricks, Base],
            [
                new EnginePlacement("3020", 0, "05131D", 0, 0, 0, 4, 2, 1, false, -1, 1),
                new EnginePlacement("3001", 4, "C91A09", 0, 1, 0, 4, 2, 3, false, 0, 2),
                new EnginePlacement("3001", 4, "C91A09", 0, 4, 0, 4, 2, 3, false, 1, 2),
                new EnginePlacement("3001", 4, "C91A09", 0, 7, 0, 4, 2, 3, false, 2, 2),
                new EnginePlacement("3001", 4, "C91A09", 0, 10, 0, 4, 2, 3, false, 3, 3),
                new EnginePlacement("3003", 15, "FFFFFF", 0, 13, 0, 2, 2, 3, false, 4, 3),
                new EnginePlacement("3003", 15, "FFFFFF", 2, 13, 0, 2, 2, 3, false, 4, 3)
            ],
            [
                new EngineStep(1, "base", -1, [Base]),
                new EngineStep(2, "layer", 0, [RedBricks]),
                new EngineStep(3, "layer", 3, [RedBrick, WhiteBricks])
            ],
            new EngineStats(7, 3, 5, 4, 2, 16),
            "0 Faro\n1 0 40 0 20 1 0 0 0 1 0 0 0 1 3020.dat\n0 STEP\n"));

    public static EngineBuildResult Invalid(params string[] messages) =>
        new("invalid", messages.Select(m => new EngineProblem("floating_region", m)).ToList(), [], null);

    public Queue<Result<EngineBuildResult>> Builds { get; } = new();

    public List<EngineBuildRequest> Requests { get; } = [];

    public List<EngineRenderRequest> Renders { get; } = [];

    public Result<string> RenderResult { get; set; } = Svg;

    public List<EngineBuildRequest> Previews { get; } = [];

    public Result<string> PreviewResult { get; set; } = Svg;

    public Task<Result<EngineBuildResult>> BuildAsync(EngineBuildRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Builds.TryDequeue(out var result) ? result : Result.Success(Valid));
    }

    public Task<Result<string>> RenderAsync(EngineRenderRequest request, CancellationToken cancellationToken)
    {
        Renders.Add(request);
        return Task.FromResult(RenderResult);
    }

    public Task<Result<string>> PreviewAsync(EngineBuildRequest request, CancellationToken cancellationToken)
    {
        Previews.Add(request);
        return Task.FromResult(PreviewResult);
    }
}
