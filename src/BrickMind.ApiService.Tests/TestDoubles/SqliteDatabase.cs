using BrickMind.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Tests.TestDoubles;

/// <summary>
/// Database SQLite in memoria con lo schema di <see cref="AppDbContext"/>: a differenza del provider
/// InMemory applica chiavi primarie, indici univoci e chiavi esterne. Vive finché resta aperta la connessione.
/// </summary>
public sealed class SqliteDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public SqliteDatabase()
    {
        _connection.Open();
        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    /// <summary>Nuovo contesto (change tracker vuoto) sullo stesso database.</summary>
    public AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();
}
