using BrickMind.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BrickMind.MigrationService;

/// <summary>
/// Usata solo da <c>dotnet ef</c> per generare le migration: a runtime la connection string
/// è fornita da Aspire, quindi qui basta un valore fittizio (non viene aperta alcuna connessione).
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(
                "Server=localhost;Database=brickminddb;Integrated Security=true;TrustServerCertificate=true",
                sql => sql.MigrationsAssembly(AppDbContext.MigrationsAssembly))
            .Options;

        return new AppDbContext(options);
    }
}
