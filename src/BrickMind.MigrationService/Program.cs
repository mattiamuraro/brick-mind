using BrickMind.Data;
using BrickMind.MigrationService;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

// OpenTelemetry, health check e resilienza di Aspire: log e trace delle migration
// sono visibili nella dashboard.
builder.AddServiceDefaults();

// DbContext registrato a mano per indicare l'assembly delle migration (questo progetto),
// poi arricchito dall'integrazione Aspire con retry, health check e telemetria.
builder.Services.AddDbContextPool<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString(AppDbContext.ResourceName),
        sql => sql.MigrationsAssembly(AppDbContext.MigrationsAssembly)));
builder.EnrichSqlServerDbContext<AppDbContext>();

builder.Services.AddHostedService<MigrationWorker>();

var host = builder.Build();
await host.RunAsync();
