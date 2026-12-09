using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrickMind.ApiService.Domain.Playground;

/// <summary>Bozza di una costruzione: descrive l'idea senza ancora pezzi e istruzioni.</summary>
/// <param name="Dimensions">Ingombro indicativo, es. "circa 32 x 16 bottoncini, alto 12 cm".</param>
/// <param name="EstimatedPartCount">Numero di pezzi stimato.</param>
/// <param name="Colors">Colori principali (nomi del catalogo Rebrickable, es. "Red").</param>
/// <param name="Elements">
/// Scheda di progetto: le parti della costruzione come le ha capite il portale. Il progetto completo deve
/// contenerle tutte (stessi id nei componenti della scena, stessi colori).
/// </param>
public sealed record DesignDraft(
    string Title,
    string Summary,
    IReadOnlyList<string> Features,
    string? Dimensions,
    int EstimatedPartCount,
    IReadOnlyList<string> Colors,
    IReadOnlyList<DesignElement>? Elements = null);

/// <summary>Parte della costruzione nella scheda di progetto.</summary>
/// <param name="Id">Identificativo breve (es. "corpo", "manico"), usato anche dal componente della scena.</param>
/// <param name="Description">Descrizione per l'utente, in italiano.</param>
/// <param name="Color">Colore (nome Rebrickable), se la parte ne ha uno principale.</param>
public sealed record DesignElement(string Id, string Description, string? Color = null);

/// <summary>Pezzo (forma + colore) con la quantità necessaria.</summary>
/// <param name="PartNumber">Codice del pezzo nel catalogo Rebrickable/LDraw, es. "3001".</param>
/// <param name="ColorName">Nome del colore nel catalogo Rebrickable, es. "Light Bluish Gray".</param>
/// <param name="ColorRgb">Colore in esadecimale senza <c>#</c>, se noto.</param>
public sealed record BuildPart(string PartNumber, string Name, string ColorName, int Quantity, string? ColorRgb = null);

/// <summary>Passo delle istruzioni con i pezzi da aggiungere.</summary>
public sealed record BuildStep(int Number, string Title, string Instructions, IReadOnlyList<BuildPart> Parts);

/// <summary>Pezzo collocato nel modello (coordinate in bottoncini, quota in piastre).</summary>
/// <param name="Step">Passo delle istruzioni in cui il pezzo viene montato.</param>
/// <param name="Shape"><c>box</c>, <c>slope</c> (tegola), <c>corner</c> (angolo) o <c>ridge</c> (colmo).</param>
/// <param name="Facing">Orientamento di tegole, angoli e colmi (es. "-z", "+x-z", "x").</param>
public sealed record BuildPlacement(
    string PartNumber,
    string ColorRgb,
    int X,
    int Y,
    int Z,
    int SizeX,
    int SizeZ,
    int Height,
    int Step,
    string Shape = "box",
    string? Facing = null);

/// <summary>Adattamento applicato dal motore per rendere il modello costruibile.</summary>
public sealed record BuildWarning(string Code, string Message);

/// <summary>
/// Progetto completo: istruzioni passo passo e distinta dei pezzi. La distinta è sempre la somma
/// dei pezzi dei passi, così le due viste non possono divergere.
/// </summary>
/// <param name="Placements">Posizione di ogni pezzo, verificata dal motore di costruzione (immagini e LDraw).</param>
/// <param name="Warnings">Adattamenti applicati dal motore.</param>
/// <param name="LDraw">Modello in formato LDraw (.ldr), apribile con LeoCAD, Stud.io, LDView.</param>
public sealed record BuildPlan(
    string Title,
    string Description,
    string? Dimensions,
    string? Difficulty,
    IReadOnlyList<BuildStep> Steps,
    IReadOnlyList<BuildPlacement>? Placements = null,
    IReadOnlyList<BuildWarning>? Warnings = null,
    string? LDraw = null)
{
    [JsonIgnore]
    public IReadOnlyList<BuildPart> Parts => AggregateParts(Steps.SelectMany(s => s.Parts));

    [JsonIgnore]
    public int PartCount => Steps.Sum(s => s.Parts.Sum(p => p.Quantity));

    /// <summary>Somma le quantità per pezzo + colore (colore senza distinzione di maiuscole).</summary>
    public static IReadOnlyList<BuildPart> AggregateParts(IEnumerable<BuildPart> parts) =>
        parts
            .GroupBy(p => (p.PartNumber.ToUpperInvariant(), p.ColorName.ToUpperInvariant()))
            .Select(g => g.First() with { Quantity = g.Sum(p => p.Quantity) })
            .OrderByDescending(p => p.Quantity)
            .ThenBy(p => p.PartNumber, StringComparer.Ordinal)
            .ThenBy(p => p.ColorName, StringComparer.Ordinal)
            .ToList();
}

/// <summary>Serializzazione di bozze e progetti nelle colonne JSON di <c>PlaygroundProject</c>.</summary>
public static class DesignJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string? json)
        where T : class =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<T>(json, Options);
}
