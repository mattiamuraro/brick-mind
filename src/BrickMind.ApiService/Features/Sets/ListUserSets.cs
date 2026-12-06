using BrickMind.ApiService.Shared;
using BrickMind.Data.Sets;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Sets;

/// <summary>
/// Elenco paginato dei set dell'utente con filtri e ordinamento eseguiti sul database.
/// </summary>
public static class ListUserSets
{
    public const int DefaultPageSize = 24;
    public const int MaxPageSize = 100;

    public static class SortOptions
    {
        public const string AddedDesc = "-added";
        public const string Added = "added";
        public const string Name = "name";
        public const string NameDesc = "-name";
        public const string SetNumber = "setNumber";
        public const string Parts = "parts";
        public const string PartsDesc = "-parts";

        public static readonly IReadOnlySet<string> All =
            new HashSet<string>([AddedDesc, Added, Name, NameDesc, SetNumber, Parts, PartsDesc]);
    }

    /// <summary>Parametri in query string; tutti opzionali.</summary>
    public sealed record Filter(
        string? SetNumber = null,
        string? Name = null,
        int? MinParts = null,
        int? MaxParts = null,
        bool? IsAvailable = null,
        string? Sort = null,
        int? Page = null,
        int? PageSize = null);

    public sealed record Item(
        Guid Id,
        string SetNumber,
        string Name,
        int? Year,
        int NumParts,
        string? ImageUrl,
        bool? IsAvailable,
        int Quantity,
        DateTime CreatedAtUtc);

    /// <summary>Minimo e massimo dei pezzi nell'intera collezione: limiti dello slider.</summary>
    public sealed record PartsRange(int Min, int Max);

    public sealed record Response(
        IReadOnlyList<Item> Items,
        int TotalCount,
        int Page,
        int PageSize,
        PartsRange? PartsRange);

    public sealed class Validator : AbstractValidator<Filter>
    {
        public Validator()
        {
            RuleFor(x => x.SetNumber).MaximumLength(CatalogSet.SetNumberMaxLength);
            RuleFor(x => x.Name).MaximumLength(CatalogSet.NameMaxLength);
            RuleFor(x => x.MinParts).GreaterThanOrEqualTo(0);
            RuleFor(x => x.MaxParts).GreaterThanOrEqualTo(0);
            RuleFor(x => x.MaxParts)
                .GreaterThanOrEqualTo(x => x.MinParts)
                .When(x => x.MinParts is not null && x.MaxParts is not null)
                .WithMessage("Il numero massimo di pezzi deve essere maggiore o uguale al minimo.");
            RuleFor(x => x.Sort)
                .Must(s => s is null || SortOptions.All.Contains(s))
                .WithMessage($"Ordinamento non valido. Valori ammessi: {string.Join(", ", SortOptions.All)}.");
            RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
            RuleFor(x => x.PageSize).InclusiveBetween(1, MaxPageSize);
        }
    }

    public sealed class Handler(AppDbContext dbContext, IValidator<Filter> validator)
    {
        public async Task<Result<Response>> HandleAsync(Guid userId, Filter filter, CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(filter, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            var page = filter.Page ?? 1;
            var pageSize = filter.PageSize ?? DefaultPageSize;

            var owned = dbContext.UserSets.AsNoTracking().Where(s => s.UserId == userId);
            var filtered = ApplyFilter(owned, filter);

            var totalCount = await filtered.CountAsync(cancellationToken);

            var items = await ApplySort(filtered, filter.Sort)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(s => new Item(
                    s.Id,
                    s.SetNumber,
                    s.Set!.Name,
                    s.Set.Year,
                    s.Set.NumParts,
                    s.Set.ImageUrl,
                    s.Set.IsAvailable,
                    s.Quantity,
                    s.CreatedAtUtc))
                .ToListAsync(cancellationToken);

            var range = await owned
                .GroupBy(_ => 1)
                .Select(g => new PartsRange(g.Min(s => s.Set!.NumParts), g.Max(s => s.Set!.NumParts)))
                .SingleOrDefaultAsync(cancellationToken);

            return new Response(items, totalCount, page, pageSize, range);
        }

        internal static IQueryable<UserSet> ApplyFilter(IQueryable<UserSet> query, Filter filter)
        {
            if (!string.IsNullOrWhiteSpace(filter.SetNumber))
            {
                var setNumber = filter.SetNumber.Trim();
                query = query.Where(s => s.SetNumber.Contains(setNumber));
            }

            if (!string.IsNullOrWhiteSpace(filter.Name))
            {
                var name = filter.Name.Trim();
                query = query.Where(s => s.Set!.Name.Contains(name));
            }

            if (filter.MinParts is { } minParts)
            {
                query = query.Where(s => s.Set!.NumParts >= minParts);
            }

            if (filter.MaxParts is { } maxParts)
            {
                query = query.Where(s => s.Set!.NumParts <= maxParts);
            }

            if (filter.IsAvailable is { } isAvailable)
            {
                query = query.Where(s => s.Set!.IsAvailable == isAvailable);
            }

            return query;
        }

        internal static IQueryable<UserSet> ApplySort(IQueryable<UserSet> query, string? sort) =>
            (sort ?? SortOptions.AddedDesc) switch
            {
                SortOptions.Added => query.OrderBy(s => s.CreatedAtUtc).ThenBy(s => s.Id),
                SortOptions.Name => query.OrderBy(s => s.Set!.Name).ThenBy(s => s.SetNumber),
                SortOptions.NameDesc => query.OrderByDescending(s => s.Set!.Name).ThenBy(s => s.SetNumber),
                SortOptions.SetNumber => query.OrderBy(s => s.SetNumber),
                SortOptions.Parts => query.OrderBy(s => s.Set!.NumParts).ThenBy(s => s.SetNumber),
                SortOptions.PartsDesc => query.OrderByDescending(s => s.Set!.NumParts).ThenBy(s => s.SetNumber),
                _ => query.OrderByDescending(s => s.CreatedAtUtc).ThenByDescending(s => s.Id)
            };
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("sets", async (
                    [AsParameters] Filter filter,
                    System.Security.Claims.ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(userId, filter, ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("ListUserSets")
                .WithTags("Sets")
                .Produces<Response>()
                .ProducesValidationProblem();
        }
    }
}
