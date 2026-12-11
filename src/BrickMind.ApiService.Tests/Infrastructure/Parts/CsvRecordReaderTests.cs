using BrickMind.ApiService.Infrastructure.Parts;

namespace BrickMind.ApiService.Tests.Infrastructure.Parts;

public class CsvRecordReaderTests
{
    private static async Task<List<string[]>> ReadAllAsync(string csv, params string[] columns)
    {
        var reader = await CsvRecordReader.OpenAsync(new StringReader(csv), CancellationToken.None);
        var indexes = columns.Select(reader.Column).ToArray();
        var rows = new List<string[]>();
        while (await reader.ReadAsync(CancellationToken.None))
        {
            rows.Add(indexes.Select(i => reader[i]).ToArray());
        }

        return rows;
    }

    [Test]
    public async Task Read_PlainRecords_ReturnsFieldsByColumnName()
    {
        var rows = await ReadAllAsync("part_num,name\n3001,Brick 2 x 4\n3020,Plate 2 x 4\n", "name", "part_num");

        Assert.That(rows, Is.EqualTo(new[] { new[] { "Brick 2 x 4", "3001" }, new[] { "Plate 2 x 4", "3020" } }));
    }

    [Test]
    public async Task Read_QuotedFields_HandlesCommasEscapedQuotesAndNewLines()
    {
        const string csv = "part_num,name\n" +
                           "973pr1,\"Torso, \"\"Classic\"\" Space\"\n" +
                           "x1,\"Line one\nline two\"\n";

        var rows = await ReadAllAsync(csv, "part_num", "name");

        Assert.Multiple(() =>
        {
            Assert.That(rows[0], Is.EqualTo(new[] { "973pr1", "Torso, \"Classic\" Space" }));
            Assert.That(rows[1], Is.EqualTo(new[] { "x1", "Line one\nline two" }));
        });
    }

    [Test]
    public async Task Read_EmptyLinesAndMissingTrailingFields_AreTolerated()
    {
        var rows = await ReadAllAsync("a,b,c\n1,2\n\n4,5,6\n", "a", "c");

        Assert.That(rows, Is.EqualTo(new[] { new[] { "1", "" }, new[] { "4", "6" } }));
    }

    [Test]
    public async Task Column_Missing_ThrowsBecauseTheSourceFormatChanged()
    {
        var reader = await CsvRecordReader.OpenAsync(new StringReader("a,b\n"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(() => reader.Column("c"), Throws.TypeOf<InvalidDataException>());
            Assert.That(reader.OptionalColumn("c"), Is.EqualTo(-1));
        });
    }

    [Test]
    public void Open_EmptyFile_Throws()
    {
        Assert.That(
            async () => await CsvRecordReader.OpenAsync(new StringReader(""), CancellationToken.None),
            Throws.TypeOf<InvalidDataException>());
    }

    [Test]
    public async Task GetIntAndGetBool_ParseRebrickableValues()
    {
        var reader = await CsvRecordReader.OpenAsync(new StringReader("n,t\n-1,True\nx,False\n"), CancellationToken.None);

        await reader.ReadAsync(CancellationToken.None);
        var first = (reader.GetInt(0), reader.GetBool(1));
        await reader.ReadAsync(CancellationToken.None);
        var second = (reader.GetInt(0), reader.GetBool(1));

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(((int?)-1, true)));
            Assert.That(second, Is.EqualTo(((int?)null, false)));
        });
    }
}
