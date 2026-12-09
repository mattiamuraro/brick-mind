using System.Text.Json;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Playground.BuildEngine;

/// <summary>Modalità del motore: <c>strict</c> segnala i problemi, <c>repair</c> li corregge da solo.</summary>
public static class BuildEngineModes
{
    public const string Strict = "strict";
    public const string Repair = "repair";
}

public sealed record EngineInventoryItem(string PartNum, string Color, long Quantity);

/// <param name="Inventory">Se presente il modello usa solo questi pezzi.</param>
public sealed record EngineBuildRequest(
    string Title,
    BuildScene Scene,
    IReadOnlyList<EngineInventoryItem>? Inventory,
    string Mode = BuildEngineModes.Strict);

public sealed record EngineProblem(string Code, string Message, IReadOnlyDictionary<string, JsonElement>? Details = null);

public sealed record EnginePart(string PartNum, string Name, int ColorId, string ColorName, string ColorRgb, int Quantity);

public sealed record EnginePlacement(
    string PartNum,
    int ColorId,
    string ColorRgb,
    int X,
    int Y,
    int Z,
    int SizeX,
    int SizeZ,
    int Height,
    bool Rotated,
    int Layer,
    int Step,
    string Shape = "box",
    string? Facing = null);

/// <param name="Kind"><c>base</c>, <c>layer</c> (strato) o <c>attach</c> (pezzi agganciati da sotto).</param>
/// <param name="Layer">Strato di mattoncini (0 = il primo sopra la base, -1 = base).</param>
public sealed record EngineStep(int Number, string Kind, int Layer, IReadOnlyList<EnginePart> Parts);

/// <param name="HeightPlates">Altezza in piastre (un mattoncino = 3 piastre).</param>
public sealed record EngineStats(int PartCount, int UniquePartCount, int LayerCount, int Width, int Depth, int HeightPlates);

public sealed record EngineBuild(
    IReadOnlyList<EnginePart> Parts,
    IReadOnlyList<EnginePlacement> Placements,
    IReadOnlyList<EngineStep> Steps,
    EngineStats Stats,
    string Ldraw);

public sealed record EngineBuildResult(
    string Status,
    IReadOnlyList<EngineProblem> Issues,
    IReadOnlyList<EngineProblem> Warnings,
    EngineBuild? Build)
{
    public bool IsValid => Status == "ok" && Build is not null;
}

/// <param name="Step">Passo da evidenziare (precedenti attenuati, successivi nascosti); <c>null</c> = modello finito.</param>
public sealed record EngineRenderRequest(string Title, IReadOnlyList<BuildPlacement> Placements, int? Step);

/// <summary>
/// Motore di costruzione (servizio Python <c>buildengine</c>): trasforma una scena in pezzi reali,
/// verifica che tutto sia incastrato, calcola i passi di montaggio e disegna le immagini.
/// </summary>
public interface IBuildEngine
{
    Task<Result<EngineBuildResult>> BuildAsync(EngineBuildRequest request, CancellationToken cancellationToken);

    /// <summary>Immagine SVG del modello o di un passo.</summary>
    Task<Result<string>> RenderAsync(EngineRenderRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Anteprima (SVG) di una scena: il motore la costruisce correggendo da solo ciò che non regge
    /// (la modalità della richiesta è ignorata) e disegna il risultato.
    /// </summary>
    Task<Result<string>> PreviewAsync(EngineBuildRequest request, CancellationToken cancellationToken);
}

public static class BuildEngineErrors
{
    public static readonly Error Unavailable =
        Error.Unavailable(
            "Playground.BuildEngineUnavailable",
            "Il motore di costruzione non risponde. Se l'applicazione è appena partita potrebbe essere ancora in avvio: riprova tra poco.");

    public static readonly Error Unbuildable =
        Error.Failure(
            "Playground.Unbuildable",
            "Non è stato possibile ricavare un modello costruibile dalla bozza. Prova a semplificarla o a chiedere una forma più compatta.");

    public static readonly Error NothingToPreview =
        Error.NotFound("Playground.NothingToPreview", "Lo schizzo non contiene nulla di costruibile da mostrare.");
}
