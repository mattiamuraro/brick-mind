using System.Security.Claims;
using System.Text;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Features.Playground;

/// <summary>
/// Scarica il modello in formato LDraw (.ldr), con un passo per ogni passo delle istruzioni:
/// si apre con LeoCAD, BrickLink Stud.io, LDView e gli altri programmi compatibili.
/// </summary>
public static class DownloadPlaygroundModel
{
    internal const string ContentType = "application/x-ldraw";
    internal const string FallbackFileName = "modello";

    public sealed record Query(Guid UserId, Guid Id);

    public sealed record ModelFile(string FileName, byte[] Content);

    public sealed class Handler(AppDbContext dbContext)
    {
        public async Task<Result<ModelFile>> HandleAsync(Query query, CancellationToken cancellationToken)
        {
            var plan = await PlaygroundProjects.FindBuildAsync(dbContext, query.UserId, query.Id, cancellationToken);
            if (plan.IsFailure)
            {
                return plan.Error;
            }

            if (string.IsNullOrEmpty(plan.Value.LDraw))
            {
                return PlaygroundErrors.ModelUnavailable;
            }

            return new ModelFile(FileName(plan.Value.Title), Encoding.UTF8.GetBytes(plan.Value.LDraw));
        }

        /// <summary>Nome del file dal titolo: solo lettere, cifre e trattini.</summary>
        internal static string FileName(string title)
        {
            var slug = new StringBuilder();
            foreach (var c in title.Normalize(NormalizationForm.FormD))
            {
                if (char.IsAsciiLetterOrDigit(c))
                {
                    slug.Append(char.ToLowerInvariant(c));
                }
                else if ((char.IsWhiteSpace(c) || c is '-' or '_') && slug.Length > 0 && slug[^1] != '-')
                {
                    slug.Append('-');
                }
            }

            var name = slug.ToString().Trim('-');
            return (name.Length == 0 ? FallbackFileName : name[..Math.Min(name.Length, 60)].TrimEnd('-')) + ".ldr";
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet("playground/projects/{id:guid}/build/model.ldr", async (
                    Guid id,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(new Query(userId, id), ct);

                    return result.IsSuccess
                        ? Results.File(result.Value.Content, ContentType, result.Value.FileName)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("DownloadPlaygroundModel")
                .WithTags("Playground")
                .Produces(StatusCodes.Status200OK, contentType: ContentType)
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
