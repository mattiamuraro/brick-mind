using System.Text;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>
/// Lettore CSV minimale (RFC 4180) per le esportazioni di Rebrickable: prima riga di intestazione, virgole come
/// separatore, campi tra virgolette che possono contenere virgole, virgolette raddoppiate e a capo.
/// Legge un record alla volta: i file più grandi (oltre un milione di righe) non vengono caricati in memoria.
/// </summary>
public sealed class CsvRecordReader
{
    private readonly TextReader _reader;
    private readonly Dictionary<string, int> _columns;
    private List<string> _fields = [];

    private CsvRecordReader(TextReader reader, Dictionary<string, int> columns)
    {
        _reader = reader;
        _columns = columns;
    }

    /// <summary>Legge l'intestazione: le colonne si cercano per nome, l'ordine non conta.</summary>
    public static async Task<CsvRecordReader> OpenAsync(TextReader reader, CancellationToken cancellationToken)
    {
        var header = await ReadRecordAsync(reader, cancellationToken)
            ?? throw new InvalidDataException("File CSV vuoto: manca l'intestazione.");

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Count; i++)
        {
            // Il BOM UTF-8, se presente, è già rimosso dallo StreamReader.
            columns.TryAdd(header[i].Trim(), i);
        }

        return new CsvRecordReader(reader, columns);
    }

    /// <summary>Indice della colonna; eccezione se manca (il formato della sorgente è cambiato).</summary>
    public int Column(string name) =>
        _columns.TryGetValue(name, out var index)
            ? index
            : throw new InvalidDataException($"Colonna \"{name}\" assente nel file CSV.");

    /// <summary>Indice della colonna, oppure -1 se assente.</summary>
    public int OptionalColumn(string name) => _columns.GetValueOrDefault(name, -1);

    public async Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var record = await ReadRecordAsync(_reader, cancellationToken);
            if (record is null)
            {
                return false;
            }

            // Righe vuote (es. a capo finale) ignorate.
            if (record is [""])
            {
                continue;
            }

            _fields = record;
            return true;
        }
    }

    public string this[int column] => column >= 0 && column < _fields.Count ? _fields[column] : string.Empty;

    public int? GetInt(int column) =>
        int.TryParse(this[column], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    public bool GetBool(int column) =>
        this[column] is var value && (value.Equals("True", StringComparison.OrdinalIgnoreCase) || value == "t" || value == "1");

    private static async Task<List<string>?> ReadRecordAsync(TextReader reader, CancellationToken cancellationToken)
    {
        var line = await reader.ReadLineAsync(cancellationToken);
        if (line is null)
        {
            return null;
        }

        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var position = 0;

        while (true)
        {
            if (position >= line.Length)
            {
                if (!quoted)
                {
                    fields.Add(field.ToString());
                    return fields;
                }

                // A capo dentro un campo tra virgolette: il record continua sulla riga successiva.
                line = await reader.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    throw new InvalidDataException("File CSV troncato: virgolette non chiuse.");
                }

                field.Append('\n');
                position = 0;
                continue;
            }

            var c = line[position++];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (position < line.Length && line[position] == '"')
                {
                    field.Append('"');
                    position++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else
            {
                field.Append(c);
            }
        }
    }
}
