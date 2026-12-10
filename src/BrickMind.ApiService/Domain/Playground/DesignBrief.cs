using System.Text.Json.Serialization;

namespace BrickMind.ApiService.Domain.Playground;

/// <summary>
/// Riepilogo di ciò che l'utente ha deciso durante l'ideazione. Il portale lo aggiorna a ogni risposta e il
/// server lo conserva e glielo ripresenta: un modello piccolo non deve ricostruire dalla conversazione cosa
/// sa già (e smette di rifare le stesse domande).
/// </summary>
/// <param name="Subject">Cosa costruire, in poche parole.</param>
/// <param name="Size">Dimensione indicativa (es. "alta circa 10 cm", "16 x 16 bottoncini").</param>
/// <param name="Colors">Colori principali (nomi Rebrickable).</param>
/// <param name="Purpose">Esposizione o gioco.</param>
/// <param name="Style">Stile (es. realistico, cartoon, micro).</param>
/// <param name="Details">Parti o caratteristiche richieste esplicitamente.</param>
public sealed record DesignBrief(
    string? Subject = null,
    string? Size = null,
    IReadOnlyList<string>? Colors = null,
    string? Purpose = null,
    string? Style = null,
    IReadOnlyList<string>? Details = null)
{
    public const int MaxListItems = 8;

    /// <summary>Gli elementi indispensabili per una prima bozza: soggetto, dimensione e colori principali.</summary>
    [JsonIgnore]
    public bool HasEssentials => MissingEssentials.Count == 0;

    /// <summary>Nomi (in inglese, per il prompt) degli elementi indispensabili ancora da decidere.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> MissingEssentials =>
    [
        .. string.IsNullOrWhiteSpace(Subject) ? ["subject"] : Array.Empty<string>(),
        .. string.IsNullOrWhiteSpace(Size) ? ["size"] : Array.Empty<string>(),
        .. Colors is not { Count: > 0 } ? ["colors"] : Array.Empty<string>()
    ];

    [JsonIgnore]
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Subject) && string.IsNullOrWhiteSpace(Size) && Colors is not { Count: > 0 }
        && string.IsNullOrWhiteSpace(Purpose) && string.IsNullOrWhiteSpace(Style) && Details is not { Count: > 0 };

    /// <summary>
    /// Applica l'aggiornamento del portale: i valori presenti sostituiscono i precedenti, quelli assenti li
    /// lasciano invariati (un modello piccolo a volte "dimentica" un campo già deciso).
    /// </summary>
    public DesignBrief Merge(DesignBrief? update) =>
        update is null
            ? this
            : new DesignBrief(
                Pick(update.Subject, Subject),
                Pick(update.Size, Size),
                update.Colors is { Count: > 0 } ? update.Colors : Colors,
                Pick(update.Purpose, Purpose),
                Pick(update.Style, Style),
                update.Details is { Count: > 0 } ? update.Details : Details);

    private static string? Pick(string? update, string? current) =>
        string.IsNullOrWhiteSpace(update) ? current : update.Trim();
}

/// <summary>Fase della conversazione di ideazione, che decide cosa il portale deve fare nella risposta.</summary>
public enum IdeationStage
{
    /// <summary>Mancano elementi indispensabili: il portale li chiede, proponendo valori da confermare.</summary>
    Clarifying = 0,

    /// <summary>Gli elementi indispensabili sono decisi: la bozza si può generare, niente nuove domande.</summary>
    EssentialsKnown = 1,

    /// <summary>
    /// La conversazione va avanti da tempo senza gli elementi indispensabili: il portale riassume, sceglie
    /// da sé valori ragionevoli per ciò che manca e propone la bozza (l'utente può comunque continuare).
    /// </summary>
    WrapUp = 2
}

public static class Ideation
{
    /// <param name="userMessages">Messaggi scritti finora dall'utente, compresa l'idea iniziale.</param>
    /// <param name="wrapUpAfterUserMessages">Messaggi dell'utente dopo i quali il portale propone di concludere.</param>
    public static IdeationStage Stage(DesignBrief? brief, int userMessages, int wrapUpAfterUserMessages) =>
        brief?.HasEssentials == true ? IdeationStage.EssentialsKnown
        : userMessages >= Math.Max(1, wrapUpAfterUserMessages) ? IdeationStage.WrapUp
        : IdeationStage.Clarifying;
}
