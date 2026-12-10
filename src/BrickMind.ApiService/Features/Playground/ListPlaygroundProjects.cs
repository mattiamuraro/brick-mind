using System.Security.Claims;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Playground;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>Elenco paginato dei progetti del Playground, con filtri e ordinamento eseguiti sul database.</summary>
public static class ListPlaygroundProjects
{
    public const int DefaultPageSize = 24;
    public const int MaxPageSize = 100;

    public static class SortOptions
    {
        public const string UpdatedDesc = "-updated";
        public const string Updated = "updated";
        public const string CreatedDesc = "-created";
        public const string Title = "title";
        public const string TitleDesc = "-title";
        public const string Parts = "parts";
        public const string PartsDesc = "-parts";

        public static readonly IReadOnlySet<string> All =
            new HashSet<string>([UpdatedDesc, Updated, CreatedDesc, Title, TitleDesc, Parts, PartsDesc]);
    }

    /// <summary>Parametri in query string; tutti opzionali.</summary>
    /// <param name="Status">
    /// Uno tra <c>ideation</c>, <c>draft</c>, <c>completed</c> (fase del progetto), <c>working</c>
    /// (il portale ci sta lavorando) e <c>failed</c> (l'ultima richiesta al portale non è riuscita).
    /// </param>
    public sealed record Filter(
        string? Title = null,
        string? Status = null,
        string? Sort = null,
        int? Page = null,
        int? PageSize = null);

    /// <summary>Lavoro del portale sul progetto (tipo e stato, come in <see cref="PlaygroundJobDetails"/>).</summary>
    public sealed record JobSummary(string Kind, string State);

    public const string WorkingStatus = "working";
    public const string FailedStatus = "failed";

    private static readonly IReadOnlySet<string> Statuses =
        new HashSet<string>([.. ProjectStatuses.All, WorkingStatus, FailedStatus]);

    public sealed record Item(
        Guid Id,
        string Title,
        string Status,
        int PartCount,
        int DraftVersion,
        int PreviewVersion,
        int BuildVersion,
        string? CoverColorRgb,
        bool UseOwnedPartsOnly,
        JobSummary? Job,
        DateTime CreatedAtUtc,
        DateTime UpdatedAtUtc);

    public sealed record Response(IReadOnlyList<Item> Items, int TotalCount, int Page, int PageSize);

    public sealed class Validator : AbstractValidator<Filter>
    {
        public Validator()
        {
            RuleFor(x => x.Title).MaximumLength(PlaygroundProject.TitleMaxLength);
            RuleFor(x => x.Status)
                .Must(s => s is null || Statuses.Contains(s))
                .WithMessage($"Stato non valido. Valori ammessi: {string.Join(", ", Statuses)}.");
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

            var query = ApplyFilter(
                dbContext.PlaygroundProjects.AsNoTracking().Where(p => p.UserId == userId),
                filter);

            var totalCount = await query.CountAsync(cancellationToken);

            var rows = await ApplySort(query, filter.Sort)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(p => new
                {
                    p.Id,
                    p.Title,
                    p.Status,
                    p.PartCount,
                    p.DraftVersion,
                    p.PreviewVersion,
                    p.BuildVersion,
                    p.CoverColorRgb,
                    p.UseOwnedPartsOnly,
                    p.JobKind,
                    p.JobState,
                    p.CreatedAtUtc,
                    p.UpdatedAtUtc
                })
                .ToListAsync(cancellationToken);

            var items = rows
                .Select(p => new Item(
                    p.Id,
                    p.Title,
                    ProjectStatuses.ToApi(p.Status),
                    p.PartCount,
                    p.DraftVersion,
                    p.PreviewVersion,
                    p.BuildVersion,
                    p.CoverColorRgb,
                    p.UseOwnedPartsOnly,
                    PlaygroundJobs.StateToApi(p.JobState) is { } state
                        ? new JobSummary(PlaygroundJobs.KindToApi(p.JobKind), state)
                        : null,
                    p.CreatedAtUtc,
                    p.UpdatedAtUtc))
                .ToList();

            return new Response(items, totalCount, page, pageSize);
        }

        internal static IQueryable<PlaygroundProject> ApplyFilter(IQueryable<PlaygroundProject> query, Filter filter)
        {
            if (!string.IsNullOrWhiteSpace(filter.Title))
            {
                var title = filter.Title.Trim();
                query = query.Where(p => p.Title.Contains(title));
            }

            if (ProjectStatuses.Parse(filter.Status) is { } status)
            {
                query = query.Where(p => p.Status == status);
            }
            else if (filter.Status == WorkingStatus)
            {
                query = query.Where(p => p.JobState == PlaygroundJobState.Queued || p.JobState == PlaygroundJobState.Running);
            }
            else if (filter.Status == FailedStatus)
            {
                query = query.Where(p => p.JobState == PlaygroundJobState.Failed);
            }

            return query;
        }

        internal static IQueryable<PlaygroundProject> ApplySort(IQueryable<PlaygroundProject> query, string? sort) =>
            (sort ?? SortOptions.UpdatedDesc) switch
            {
                SortOptions.Updated => query.OrderBy(p => p.UpdatedAtUtc).ThenBy(p => p.Id),
                SortOptions.CreatedDesc => query.OrderByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.Id),
                SortOptions.Title => query.OrderBy(p => p.Title).ThenBy(p => p.Id),
                SortOptions.TitleDesc => query.OrderByDescending(p => p.Title).ThenBy(p => p.Id),
                SortOptions.Parts => query.OrderBy(p => p.PartCount).ThenBy(p => p.Title),
                SortOptions.PartsDesc => query.OrderByDescending(p => p.PartCount).ThenBy(p => p.Title),
                _ => query.OrderByDescending(p => p.UpdatedAtUtc).ThenByDescending(p => p.Id)
            };
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("playground/projects", async (
                    [AsParameters] Filter filter,
                    ClaimsPrincipal principal,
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
                .WithName("ListPlaygroundProjects")
                .WithTags("Playground")
                .Produces<Response>()
                .ProducesValidationProblem();
        }
    }
}
