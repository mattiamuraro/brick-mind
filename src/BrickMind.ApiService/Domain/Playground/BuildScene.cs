namespace BrickMind.ApiService.Domain.Playground;

/// <summary>
/// Solido della scena progettata dal modello linguistico. Unità: X e Z in bottoncini, Y in mattoncini.
/// <list type="bullet">
/// <item><c>box</c>: angolo minimo (X, Y, Z) e Width (X), Depth (Z), Height (Y).</item>
/// <item><c>cylinder</c> (verticale): centro (X, Z), base Y, Radius e Height.</item>
/// <item><c>sphere</c>: centro (X, Y, Z) e Radius.</item>
/// <item><c>pyramid</c>: come box, si restringe verso l'alto.</item>
/// <item><c>roof</c>: come box, tetto a capanna con il colmo lungo <c>Axis</c> ("x" o "z").</item>
/// </list>
/// I solidi successivi ricolorano i precedenti; con <c>Carve</c> scavano. Con <c>Slopes</c> i gradini
/// diventano tegole 45° (se non indicato: sì per roof, pyramid e sphere).
/// </summary>
public sealed record SceneShape(
    string Type,
    double X,
    double Y,
    double Z,
    double? Width = null,
    double? Depth = null,
    double? Height = null,
    double? Radius = null,
    string? Axis = null,
    string? Color = null,
    bool Carve = false,
    bool? Slopes = null);

/// <summary>Posizione di un componente rispetto a un solido già descritto.</summary>
/// <param name="To">Id del solido di riferimento.</param>
/// <param name="Side"><c>top</c>, <c>bottom</c>, <c>left</c>, <c>right</c>, <c>front</c> o <c>back</c>.</param>
/// <param name="Align">Allineamento sull'altro asse: <c>center</c>, <c>start</c> o <c>end</c>.</param>
public sealed record ComponentAttach(
    string To,
    string Side = "top",
    string Align = "center",
    double Dx = 0,
    double Dy = 0,
    double Dz = 0);

/// <summary>
/// Componente della scena: il progettista indica dimensioni e relazioni, il motore calcola le posizioni.
/// <list type="bullet">
/// <item>Solidi <c>block</c>, <c>cylinder</c>, <c>sphere</c>, <c>pyramid</c>, <c>roof</c>: con <c>Attach</c> si
/// collocano rispetto a un altro solido, altrimenti in (X, Y, Z); <c>Hollow</c> li svuota.</item>
/// <item><c>profile</c>: sagoma disegnata con <c>Pixels</c> ed estrusa lungo <c>Axis</c> (lettere, sagome).</item>
/// <item><c>handle</c> (manico), <c>wheels</c> (ruote), <c>decal</c> (decorazione dipinta) e <c>opening</c>
/// (porta o finestra) si applicano al solido <c>On</c>, sulla faccia <c>Face</c>; con <c>Pixels</c> sono un
/// disegno a griglia (scritte, bandiere, facce).</item>
/// </list>
/// <c>Pixels</c>: righe di caratteri (la prima in alto), <c>Palette</c>: colore di ogni carattere.
/// <c>Repeat</c> copie in fila lungo <c>RepeatAlong</c> ("x", "z" o "y"), a distanza <c>RepeatGap</c>.
/// </summary>
public sealed record SceneComponent(
    string Type,
    string? Id = null,
    string? Color = null,
    double? Width = null,
    double? Depth = null,
    double? Height = null,
    double? Radius = null,
    string? Axis = null,
    bool? Slopes = null,
    bool Hollow = false,
    int Wall = 1,
    bool Floor = true,
    bool OpenTop = true,
    double X = 0,
    double Y = 0,
    double Z = 0,
    ComponentAttach? Attach = null,
    string? On = null,
    string? Face = null,
    string Pattern = "fill",
    double? Elevation = null,
    double Offset = 0,
    IReadOnlyList<string>? Pixels = null,
    IReadOnlyDictionary<string, string>? Palette = null,
    int Repeat = 1,
    string? RepeatAlong = null,
    double? RepeatGap = null);

/// <summary>Scena da trasformare in mattoncini reali.</summary>
/// <param name="Base">Aggiunge una piastra base sotto il modello.</param>
/// <param name="BaseColor">Colore della base (nome Rebrickable).</param>
/// <param name="Components">Componenti collegati, applicati dopo i solidi.</param>
public sealed record BuildScene(
    IReadOnlyList<SceneShape> Shapes,
    bool Base = true,
    string? BaseColor = null,
    IReadOnlyList<SceneComponent>? Components = null)
{
    /// <summary>Colori usati da solidi, componenti e base (senza distinzione di maiuscole).</summary>
    public IReadOnlySet<string> Colors() =>
        Shapes.Select(s => s.Color)
            .Concat((Components ?? []).Select(c => c.Color ?? (c.Type == "wheels" ? "Black" : null)))
            .Concat((Components ?? []).SelectMany(c => c.Palette?.Values ?? []))
            .Append(BaseColor)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Progetto proposto dal progettista: descrizione e forma, ancora da tradurre in pezzi reali.</summary>
public sealed record DesignedModel(string Title, string Description, string? Difficulty, BuildScene Scene);
