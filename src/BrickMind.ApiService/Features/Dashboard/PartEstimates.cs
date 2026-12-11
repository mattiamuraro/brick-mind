using System.Globalization;
using System.Text.RegularExpressions;

namespace BrickMind.ApiService.Features.Dashboard;

/// <summary>
/// Stima di peso, altezza e prezzo di un pezzo a partire dal nome del catalogo (es. <c>Brick 2 x 4</c>).
/// I cataloghi esterni non forniscono questi dati: i valori sono approssimazioni basate sulle misure
/// standard dei mattoncini (mattone 9,6 mm, piastra/tile 3,2 mm), su pesi medi rilevati e sui prezzi
/// di listino del servizio Pick a Brick dello store LEGO italiano (pezzo acquistato sfuso, in euro).
/// LEGO non espone un'API pubblica per i prezzi dei singoli pezzi: i coefficienti vanno aggiornati a mano.
/// </summary>
public static partial class PartEstimates
{
    public const double BrickHeightMm = 9.6;
    public const double PlateHeightMm = 3.2;

    /// <summary>Valori usati per i pezzi non riconosciuti (minifigure, Technic, pendenze, ecc.).</summary>
    public const double DefaultWeightGrams = 0.8;
    public const double DefaultHeightMm = 5.0;

    /// <summary>Prezzo medio Pick a Brick dei pezzi non riconosciuti.</summary>
    public const decimal DefaultPriceEur = 0.10m;

    /// <param name="PriceEur">Prezzo di listino stimato del pezzo comprato sfuso su Pick a Brick.</param>
    public readonly record struct Estimate(double WeightGrams, double HeightMm, decimal PriceEur);

    /// <summary>
    /// <c>true</c> se il nome è di un mattoncino, una piastra o una tile con misure riconosciute;
    /// altrimenti <see cref="For"/> restituisce i valori medi.
    /// </summary>
    public static bool IsRecognized(string partName) => ShapeRegex().IsMatch(partName);

    public static Estimate For(string partName)
    {
        var match = ShapeRegex().Match(partName);
        if (!match.Success)
        {
            return new Estimate(DefaultWeightGrams, DefaultHeightMm, DefaultPriceEur);
        }

        var width = Parse(match.Groups["w"].Value);
        var length = Parse(match.Groups["l"].Value);
        var studs = width * length;

        if (match.Groups["kind"].Value.Equals("Brick", StringComparison.OrdinalIgnoreCase))
        {
            // "Brick 1 x 2 x 3": la terza misura è l'altezza in mattoni.
            var bricksHigh = match.Groups["h"].Success ? Parse(match.Groups["h"].Value) : 1;
            // Brick 1x1 ≈ 0,4 g / 0,08 €, Brick 2x4 ≈ 2,3 g / 0,20 €.
            return new Estimate(
                (0.13 + 0.27 * studs) * bricksHigh,
                BrickHeightMm * bricksHigh,
                Price(0.06m + 0.017m * (decimal)(studs * bricksHigh)));
        }

        // Plate/Tile: Plate 1x1 ≈ 0,15 g / 0,05 €, Plate 2x4 ≈ 0,95 g / 0,11 €.
        return new Estimate(0.035 + 0.115 * studs, PlateHeightMm, Price(0.04m + 0.009m * (decimal)studs));
    }

    /// <param name="WidthStuds">Lato corto in stud.</param>
    /// <param name="LengthStuds">Lato lungo in stud.</param>
    /// <param name="HeightBricks">Altezza in mattoncini (una piastra o una tile = 1/3).</param>
    public readonly record struct Size(double WidthStuds, double LengthStuds, double HeightBricks);

    /// <summary>Ingombro ricavato dal nome; <c>null</c> se la forma non è riconosciuta (vedi <see cref="IsRecognized"/>).</summary>
    public static Size? SizeOf(string partName)
    {
        var match = ShapeRegex().Match(partName);
        if (!match.Success)
        {
            return null;
        }

        var a = Parse(match.Groups["w"].Value);
        var b = Parse(match.Groups["l"].Value);
        var height = match.Groups["kind"].Value.Equals("Brick", StringComparison.OrdinalIgnoreCase)
            ? match.Groups["h"].Success ? Parse(match.Groups["h"].Value) : 1
            : 1.0 / 3;
        return new Size(Math.Min(a, b), Math.Max(a, b), height);
    }

    private static decimal Price(decimal value) => Math.Round(value, 3);

    private static double Parse(string value) => double.Parse(value, CultureInfo.InvariantCulture);

    [GeneratedRegex(
        @"^(?<kind>Brick|Plate|Tile)(?: Round)? (?<w>\d+) x (?<l>\d+)(?: x (?<h>\d+))?(?:\s|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShapeRegex();
}
