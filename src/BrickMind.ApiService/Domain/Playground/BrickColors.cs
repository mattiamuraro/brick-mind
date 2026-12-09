namespace BrickMind.ApiService.Domain.Playground;

/// <summary>
/// Colori più comuni del catalogo Rebrickable, per mostrare un campione di colore anche per i pezzi
/// che l'utente non possiede (per quelli posseduti il colore arriva dall'inventario dei set).
/// </summary>
public static class BrickColors
{
    private static readonly Dictionary<string, string> Rgb = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Black"] = "05131D",
        ["White"] = "FFFFFF",
        ["Red"] = "C91A09",
        ["Dark Red"] = "720E0F",
        ["Blue"] = "0055BF",
        ["Dark Blue"] = "0A3463",
        ["Medium Blue"] = "5A93DB",
        ["Medium Azure"] = "36AEBF",
        ["Dark Azure"] = "078BC9",
        ["Yellow"] = "F2CD37",
        ["Bright Light Orange"] = "F8BB3D",
        ["Orange"] = "FE8A18",
        ["Green"] = "237841",
        ["Dark Green"] = "184632",
        ["Bright Green"] = "4B9F4A",
        ["Lime"] = "BBE90B",
        ["Sand Green"] = "A0BCAC",
        ["Olive Green"] = "9B9A5A",
        ["Tan"] = "E4CD9E",
        ["Dark Tan"] = "958A73",
        ["Reddish Brown"] = "582A12",
        ["Brown"] = "583927",
        ["Dark Brown"] = "352100",
        ["Light Bluish Gray"] = "A0A5A9",
        ["Dark Bluish Gray"] = "6C6E68",
        ["Light Gray"] = "9BA19D",
        ["Dark Gray"] = "6D6E5C",
        ["Pink"] = "FC97AC",
        ["Bright Pink"] = "E4ADC8",
        ["Magenta"] = "923978",
        ["Dark Purple"] = "3F3691",
        ["Medium Lavender"] = "AC78BA",
        ["Lavender"] = "E1D5ED",
        ["Pearl Gold"] = "AA7F2E",
        ["Flat Silver"] = "898788",
        ["Trans-Clear"] = "FCFCFC",
        ["Trans-Light Blue"] = "AEEFEC",
        ["Trans-Red"] = "C91A09",
        ["Trans-Yellow"] = "F5CD2F",
        ["Trans-Orange"] = "F08F1C",
        ["Trans-Green"] = "84B68D"
    };

    /// <summary>Colore in esadecimale senza <c>#</c>, o <c>null</c> se il nome non è tra quelli noti.</summary>
    public static string? ToRgb(string? colorName) =>
        colorName is not null && Rgb.TryGetValue(colorName.Trim(), out var rgb) ? rgb : null;
}
