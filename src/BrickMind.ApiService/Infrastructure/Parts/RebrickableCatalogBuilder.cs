using BrickMind.Data.Parts;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>
/// Costruisce il catalogo dei pezzi dalle esportazioni CSV di Rebrickable (https://rebrickable.com/downloads/).
/// <para>
/// Le esportazioni non dicono se un pezzo è ancora prodotto: lo si ricava dai set in cui compare. Per ogni pezzo e
/// colore si raccolgono gli anni (minimo e massimo) e il numero di set distinti, seguendo l'inventario dei set e
/// quello delle minifigure contenute nei set (i pezzi delle minifigure non sono elencati nell'inventario del set).
/// </para>
/// </summary>
public static class RebrickableCatalogBuilder
{
    /// <summary>File letti, nell'ordine in cui servono.</summary>
    public static readonly IReadOnlyList<string> Files =
    [
        "sets", "inventories", "inventory_minifigs", "inventory_parts", "elements", "parts", "part_categories", "colors"
    ];

    public delegate Task<TextReader> OpenFile(string name, CancellationToken cancellationToken);

    /// <param name="brickLinkColorIds">Id BrickLink dei colori Rebrickable, se noti (dall'API di Rebrickable).</param>
    public static async Task<PartsCatalogSnapshot> BuildAsync(
        OpenFile open,
        IReadOnlyDictionary<int, int>? brickLinkColorIds,
        CancellationToken cancellationToken)
    {
        // 1. Anno di ogni set.
        var setIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var setYears = new List<int?>();
        await ReadAsync(open, "sets", cancellationToken, csv =>
        {
            var setNum = csv.Column("set_num");
            var year = csv.Column("year");
            return () =>
            {
                if (setIndex.TryAdd(csv[setNum], setYears.Count))
                {
                    setYears.Add(csv.GetInt(year));
                }
            };
        });

        // 2. Inventari: di un set (anche più versioni) oppure di una minifigura ("fig-...").
        var inventorySet = new Dictionary<int, int>();
        var inventoryFig = new Dictionary<int, string>();
        await ReadAsync(open, "inventories", cancellationToken, csv =>
        {
            var id = csv.Column("id");
            var setNum = csv.Column("set_num");
            return () =>
            {
                if (csv.GetInt(id) is not { } inventoryId)
                {
                    return;
                }

                if (setIndex.TryGetValue(csv[setNum], out var set))
                {
                    inventorySet[inventoryId] = set;
                }
                else if (csv[setNum].StartsWith("fig-", StringComparison.Ordinal))
                {
                    inventoryFig[inventoryId] = csv[setNum];
                }
            };
        });

        // 3. In quali set compare ogni minifigura.
        var figSets = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        await ReadAsync(open, "inventory_minifigs", cancellationToken, csv =>
        {
            var inventoryId = csv.Column("inventory_id");
            var figNum = csv.Column("fig_num");
            return () =>
            {
                if (csv.GetInt(inventoryId) is { } id && inventorySet.TryGetValue(id, out var set))
                {
                    if (!figSets.TryGetValue(csv[figNum], out var sets))
                    {
                        figSets[csv[figNum]] = sets = [];
                    }

                    sets.Add(set);
                }
            };
        });

        // 4. Pezzi di ogni inventario: anni, set e immagine per pezzo + colore.
        var partColors = new Dictionary<(string Part, int Color), PartColorAccumulator>();
        await ReadAsync(open, "inventory_parts", cancellationToken, csv =>
        {
            var inventoryId = csv.Column("inventory_id");
            var partNum = csv.Column("part_num");
            var colorId = csv.Column("color_id");
            var imgUrl = csv.OptionalColumn("img_url");
            return () =>
            {
                if (csv.GetInt(inventoryId) is not { } id || csv.GetInt(colorId) is not { } color || csv[partNum].Length == 0)
                {
                    return;
                }

                var accumulator = GetOrAdd(partColors, (csv[partNum], color));
                accumulator.ImageUrl ??= csv[imgUrl] is { Length: > 0 } url ? url : null;

                if (inventorySet.TryGetValue(id, out var set))
                {
                    accumulator.Add(set, setYears[set]);
                }
                else if (inventoryFig.TryGetValue(id, out var fig) && figSets.TryGetValue(fig, out var sets))
                {
                    foreach (var figSet in sets)
                    {
                        accumulator.Add(figSet, setYears[figSet]);
                    }
                }
            };
        });

        // 5. Codici elemento LEGO (anche di combinazioni pezzo/colore mai viste in un set).
        await ReadAsync(open, "elements", cancellationToken, csv =>
        {
            var elementId = csv.Column("element_id");
            var partNum = csv.Column("part_num");
            var colorId = csv.Column("color_id");
            return () =>
            {
                if (csv.GetInt(colorId) is { } color && csv[partNum].Length > 0 && csv[elementId].Length > 0)
                {
                    GetOrAdd(partColors, (csv[partNum], color)).ElementIds.Add(csv[elementId]);
                }
            };
        });

        // 6. Colori e categorie (servono prima dei pezzi per scartare i riferimenti sconosciuti).
        var categories = new List<ImportedCategory>();
        await ReadAsync(open, "part_categories", cancellationToken, csv =>
        {
            var id = csv.Column("id");
            var name = csv.Column("name");
            return () =>
            {
                if (csv.GetInt(id) is { } categoryId && !string.IsNullOrWhiteSpace(csv[name]))
                {
                    categories.Add(new ImportedCategory(categoryId, csv[name]));
                }
            };
        });

        var colors = new List<ImportedColor>();
        await ReadAsync(open, "colors", cancellationToken, csv =>
        {
            var id = csv.Column("id");
            var name = csv.Column("name");
            var rgb = csv.Column("rgb");
            var isTrans = csv.Column("is_trans");
            return () =>
            {
                if (csv.GetInt(id) is { } colorId && !string.IsNullOrWhiteSpace(csv[name]))
                {
                    colors.Add(new ImportedColor(
                        colorId,
                        csv[name],
                        csv[rgb],
                        csv.GetBool(isTrans),
                        brickLinkColorIds is not null && brickLinkColorIds.TryGetValue(colorId, out var bl) && bl >= 0 ? bl : null));
                }
            };
        });

        var knownColors = colors.Select(c => c.Id).ToHashSet();
        var knownCategories = categories.Select(c => c.Id).ToHashSet();
        var colorsByPart = partColors
            .Where(e => knownColors.Contains(e.Key.Color))
            .GroupBy(e => e.Key.Part, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        // 7. Pezzi.
        var parts = new List<ImportedPart>();
        var seenParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await ReadAsync(open, "parts", cancellationToken, csv =>
        {
            var partNum = csv.Column("part_num");
            var name = csv.Column("name");
            var categoryId = csv.Column("part_cat_id");
            var material = csv.OptionalColumn("part_material");
            return () =>
            {
                var number = csv[partNum].Trim();
                if (number.Length is 0 or > CatalogPart.PartNumberMaxLength
                    || string.IsNullOrWhiteSpace(csv[name])
                    || !seenParts.Add(number))
                {
                    return;
                }

                var category = csv.GetInt(categoryId) is { } c && knownCategories.Contains(c) ? c : (int?)null;
                parts.Add(BuildPart(number, csv[name], category, csv[material], colorsByPart.GetValueOrDefault(number)));
            };
        });

        return new PartsCatalogSnapshot(categories, colors, parts);
    }

    private static ImportedPart BuildPart(
        string partNumber,
        string name,
        int? categoryId,
        string? material,
        List<KeyValuePair<(string Part, int Color), PartColorAccumulator>>? colors)
    {
        if (colors is null)
        {
            return new ImportedPart(partNumber, name, categoryId, material, null, null, 0, null, []);
        }

        var allSets = new HashSet<int>();
        int? yearFrom = null, yearTo = null;
        foreach (var (_, accumulator) in colors)
        {
            allSets.UnionWith(accumulator.Sets);
            yearFrom = Min(yearFrom, accumulator.YearFrom);
            yearTo = Max(yearTo, accumulator.YearTo);
        }

        // Immagine del pezzo: quella del colore più diffuso.
        var imageUrl = colors
            .Where(e => e.Value.ImageUrl is not null)
            .OrderByDescending(e => e.Value.Sets.Count)
            .ThenBy(e => e.Key.Color)
            .Select(e => e.Value.ImageUrl)
            .FirstOrDefault();

        return new ImportedPart(
            partNumber,
            name,
            categoryId,
            material,
            yearFrom,
            yearTo,
            allSets.Count,
            imageUrl,
            colors
                .OrderBy(e => e.Key.Color)
                .Select(e => new CatalogPartColorData(
                    e.Key.Color,
                    e.Value.YearFrom,
                    e.Value.YearTo,
                    e.Value.Sets.Count,
                    e.Value.ImageUrl,
                    // Codici più recenti (numeri più alti) per primi: sono quelli ordinabili oggi.
                    e.Value.ElementIds
                        .OrderByDescending(id => id.Length)
                        .ThenByDescending(id => id, StringComparer.Ordinal)
                        .ToList()))
                .ToList());
    }

    private static async Task ReadAsync(
        OpenFile open,
        string name,
        CancellationToken cancellationToken,
        Func<CsvRecordReader, Action> bind)
    {
        using var reader = await open(name, cancellationToken);
        var csv = await CsvRecordReader.OpenAsync(reader, cancellationToken);
        var onRecord = bind(csv);
        while (await csv.ReadAsync(cancellationToken))
        {
            onRecord();
        }
    }

    private static PartColorAccumulator GetOrAdd(
        Dictionary<(string Part, int Color), PartColorAccumulator> partColors,
        (string Part, int Color) key)
    {
        if (!partColors.TryGetValue(key, out var accumulator))
        {
            partColors[key] = accumulator = new PartColorAccumulator();
        }

        return accumulator;
    }

    private static int? Min(int? a, int? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);

    private static int? Max(int? a, int? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    private sealed class PartColorAccumulator
    {
        public HashSet<int> Sets { get; } = [];

        public List<string> ElementIds { get; } = [];

        public string? ImageUrl { get; set; }

        public int? YearFrom { get; private set; }

        public int? YearTo { get; private set; }

        public void Add(int set, int? year)
        {
            if (!Sets.Add(set) || year is null)
            {
                return;
            }

            YearFrom = Min(YearFrom, year);
            YearTo = Max(YearTo, year);
        }
    }
}
