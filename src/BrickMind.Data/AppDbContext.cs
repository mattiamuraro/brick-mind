using BrickMind.Data.Parts;
using BrickMind.Data.Playground;
using BrickMind.Data.Sets;
using BrickMind.Data.Users;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.Data;

/// <summary>
/// Modello dati condiviso tra l'API (lettura/scrittura) e il MigrationService (schema).
/// Le migration vivono nell'assembly <c>BrickMind.MigrationService</c>.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    /// <summary>Nome della risorsa database nell'AppHost di Aspire.</summary>
    public const string ResourceName = "brickminddb";

    /// <summary>Assembly che contiene le migration EF Core.</summary>
    public const string MigrationsAssembly = "BrickMind.MigrationService";

    public DbSet<CatalogSet> CatalogSets => Set<CatalogSet>();

    public DbSet<UserSet> UserSets => Set<UserSet>();

    public DbSet<PlaygroundProject> PlaygroundProjects => Set<PlaygroundProject>();

    public DbSet<CatalogPart> CatalogParts => Set<CatalogPart>();

    public DbSet<CatalogPartColor> CatalogPartColors => Set<CatalogPartColor>();

    public DbSet<CatalogColor> CatalogColors => Set<CatalogColor>();

    public DbSet<CatalogPartCategory> CatalogPartCategories => Set<CatalogPartCategory>();

    public DbSet<UserPart> UserParts => Set<UserPart>();

    public DbSet<PartsImportState> PartsImportStates => Set<PartsImportState>();

    /// <summary>
    /// Chiavi di ASP.NET Core Data Protection (cifrano il cookie di autenticazione): salvate nel database
    /// sopravvivono ai riavvii e sono condivise tra più istanze dell'API.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(Schemas.Identity);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}

public static class Schemas
{
    public const string Identity = "identity";
    public const string Catalog = "catalog";
    public const string Collection = "collection";
    public const string Playground = "playground";
}
