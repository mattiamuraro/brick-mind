using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>Categorie del catalogo dei pezzi con il numero di pezzi di ciascuna (per il filtro dell'elenco).</summary>
public static class ListPartCategories
{
    public sealed record Item(int Id, string Name, int PartCount);

    public sealed class Handler(AppDbContext dbContext)
    {
        public async Task<IReadOnlyList<Item>> HandleAsync(CancellationToken cancellationToken) =>
            await dbContext.CatalogPartCategories
                .AsNoTracking()
                .Select(c => new { c.Id, c.Name, PartCount = dbContext.CatalogParts.Count(p => p.CategoryId == c.Id) })
                .Where(c => c.PartCount > 0)
                .OrderBy(c => c.Name)
                .Select(c => new Item(c.Id, c.Name, c.PartCount))
                .ToListAsync(cancellationToken);
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("parts/categories", async (Handler handler, CancellationToken ct) =>
                    Results.Ok(await handler.HandleAsync(ct)))
                .RequireAuthorization()
                .WithName("ListPartCategories")
                .WithTags("Parts")
                .Produces<IReadOnlyList<Item>>();
        }
    }
}
