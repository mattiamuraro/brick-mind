using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Parts;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>
/// Elenco paginato del catalogo dei pezzi (in produzione e ritirati), con la quantità posseduta dall'utente.
/// Filtri e ordinamento sono eseguiti sul database: il catalogo contiene decine di migliaia di pezzi.
/// </summary>
public static class ListParts
{
    public const int DefaultPageSize = 48;
    public const int MaxPageSize = 100;
    public const int SearchMaxLength = 100;

    public static class SortOptions
    {
        /// <summary>Più diffusi (presenti in più set) per primi.</summary>
        public const string Popular = "popular";
        public const string Name = "name";
        public const string NameDesc = "-name";
        public const string PartNumber = "partNumber";

        /// <summary>Usciti più di recente (ultimo anno in un set) per primi.</summary>
        public const string Newest = "newest";

        /// <summary>Più vecchi (primo anno in un set) per primi.</summary>
        public const string Oldest = "oldest";

        public static readonly IReadOnlySet<string> All =
            new HashSet<string>([Popular, Name, NameDesc, PartNumber, Newest, Oldest]);
    }

    /// <summary>Parametri in query string; tutti opzionali.</summary>
    /// <param name="Search">Codice (iniziale) o parole del nome.</param>
    /// <param name="Owned"><c>true</c>: solo i pezzi posseduti (nei set o sfusi).</param>
    public sealed record Filter(
        string? Search = null,
        int? CategoryId = null,
        string? Status = null,
        bool? Owned = null,
        string? Sort = null,
        int? Page = null,
        int? PageSize = null);

    public sealed record Item(
        string PartNumber,
        string Name,
        string? CategoryName,
        string? ImageUrl,
        int? YearFrom,
        int? YearTo,
        string Status,
        int SetCount,
        int ColorCount,
        long OwnedQuantity);

    /// <param name="LastImportedUtc">Ultimo aggiornamento del catalogo; <c>null</c> se non ancora importato.</param>
    public sealed record CatalogInfo(string Source, DateTime? LastImportedUtc, int PartCount, bool LastImportFailed);

    public sealed record Response(
        IReadOnlyList<Item> Items,
        int TotalCount,
        int Page,
        int PageSize,
        CatalogInfo Catalog);

    public sealed class Validator : AbstractValidator<Filter>
    {
        public Validator()
        {
            RuleFor(x => x.Search).MaximumLength(SearchMaxLength);
            RuleFor(x => x.Status)
                .Must(s => s is null || PartStatuses.All.Contains(s))
                .WithMessage($"Stato non valido. Valori ammessi: {string.Join(", ", PartStatuses.All)}.");
            RuleFor(x => x.Sort)
                .Must(s => s is null || SortOptions.All.Contains(s))
                .WithMessage($"Ordinamento non valido. Valori ammessi: {string.Join(", ", SortOptions.All)}.");
            RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
            RuleFor(x => x.PageSize).InclusiveBetween(1, MaxPageSize);
        }
    }

    public sealed class Handler(
        AppDbContext dbContext,
        IValidator<Filter> validator,
        IPartsCatalogSource catalogSource,
        IOptions<PartsCatalogOptions> options,
        TimeProvider timeProvider)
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
            var minYear = PartStatuses.MinProductionYear(timeProvider.GetUtcNow(), options.Value);

            var filtered = ApplyFilter(dbContext.CatalogParts.AsNoTracking(), filter, minYear, userId);
            var totalCount = await filtered.CountAsync(cancellationToken);

            var rows = await ApplySort(filtered, filter.Sort)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(p => new
                {
                    p.PartNumber,
                    p.Name,
                    CategoryName = p.Category != null ? p.Category.Name : null,
                    p.ImageUrl,
                    p.YearFrom,
                    p.YearTo,
                    p.SetCount,
                    ColorCount = p.Colors.Count()
                })
                .ToListAsync(cancellationToken);

            var owned = await PartOwnership.TotalsAsync(
                dbContext, userId, rows.Select(r => r.PartNumber).ToList(), cancellationToken);

            var items = rows
                .Select(r => new Item(
                    r.PartNumber,
                    r.Name,
                    r.CategoryName,
                    r.ImageUrl,
                    r.YearFrom,
                    r.YearTo,
                    PartStatuses.Of(r.YearTo, minYear),
                    r.SetCount,
                    r.ColorCount,
                    owned.GetValueOrDefault(r.PartNumber)))
                .ToList();

            var state = await dbContext.PartsImportStates
                .AsNoTracking()
                .SingleOrDefaultAsync(s => s.Id == PartsImportState.SingletonId, cancellationToken);
            var catalog = new CatalogInfo(
                catalogSource.Name,
                state?.LastImportedUtc,
                state?.PartCount ?? 0,
                state?.LastError is not null);

            return new Response(items, totalCount, page, pageSize, catalog);
        }

        internal IQueryable<CatalogPart> ApplyFilter(IQueryable<CatalogPart> query, Filter filter, int minYear, Guid userId)
        {
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var words = filter.Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 1)
                {
                    // Una parola: codice che inizia con il testo oppure nome che lo contiene.
                    var word = words[0];
                    query = query.Where(p => p.PartNumber.StartsWith(word) || p.Name.Contains(word));
                }
                else
                {
                    // Più parole (es. "brick 2 x 4"): i codici non hanno spazi, si cerca nel nome ogni parola.
                    foreach (var word in words)
                    {
                        query = query.Where(p => p.Name.Contains(word));
                    }
                }
            }

            if (filter.CategoryId is { } categoryId)
            {
                query = query.Where(p => p.CategoryId == categoryId);
            }

            query = filter.Status switch
            {
                PartStatuses.InProduction => query.Where(p => p.YearTo >= minYear),
                PartStatuses.Retired => query.Where(p => p.YearTo < minYear),
                PartStatuses.Unknown => query.Where(p => p.YearTo == null),
                _ => query
            };

            if (filter.Owned == true)
            {
                var inSets = PartOwnership.PartNumbersInSets(dbContext, userId);
                var loose = PartOwnership.LoosePartNumbers(dbContext, userId);
                query = query.Where(p => inSets.Contains(p.PartNumber) || loose.Contains(p.PartNumber));
            }

            return query;
        }

        internal static IQueryable<CatalogPart> ApplySort(IQueryable<CatalogPart> query, string? sort) =>
            (sort ?? SortOptions.Popular) switch
            {
                SortOptions.Name => query.OrderBy(p => p.Name).ThenBy(p => p.PartNumber),
                SortOptions.NameDesc => query.OrderByDescending(p => p.Name).ThenBy(p => p.PartNumber),
                SortOptions.PartNumber => query.OrderBy(p => p.PartNumber),
                // I pezzi senza anni (mai in un set) in fondo.
                SortOptions.Newest => query.OrderBy(p => p.YearTo == null).ThenByDescending(p => p.YearTo)
                    .ThenByDescending(p => p.SetCount).ThenBy(p => p.PartNumber),
                SortOptions.Oldest => query.OrderBy(p => p.YearFrom == null).ThenBy(p => p.YearFrom)
                    .ThenByDescending(p => p.SetCount).ThenBy(p => p.PartNumber),
                _ => query.OrderByDescending(p => p.SetCount).ThenBy(p => p.PartNumber)
            };
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("parts", async (
                    [AsParameters] Filter filter,
                    CurrentUser user,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(user.Id, filter, ct);

                    return result.ToHttpResult(value => Results.Ok(value));
                })
                .RequireAuthorization()
                .WithName("ListParts")
                .WithTags("Parts")
                .Produces<Response>()
                .ProducesValidationProblem();
        }
    }
}
