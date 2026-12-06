using System.Security.Claims;
using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Sets;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Sets;

/// <summary>
/// Modifica quantità e note di un set della collezione. Con <c>RefreshCatalog</c> i dati del set
/// (nome, foto, pezzi, disponibilità) vengono riletti dal catalogo esterno.
/// </summary>
public static class UpdateUserSet
{
    public sealed record Command(int Quantity, string? Notes, bool RefreshCatalog = false);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Quantity).InclusiveBetween(1, UserSet.MaxQuantity);
            RuleFor(x => x.Notes).MaximumLength(UserSet.NotesMaxLength);
        }
    }

    public sealed class Handler(
        AppDbContext dbContext,
        CatalogSetStore catalog,
        IValidator<Command> validator,
        TimeProvider timeProvider)
    {
        public async Task<Result<UserSetDetails>> HandleAsync(
            Guid userId,
            Guid id,
            Command command,
            CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            var userSet = await dbContext.UserSets
                .SingleOrDefaultAsync(s => s.Id == id && s.UserId == userId, cancellationToken);
            if (userSet is null)
            {
                return SetErrors.NotFound;
            }

            userSet.Update(command.Quantity, command.Notes, timeProvider.GetUtcNow().UtcDateTime);
            await dbContext.SaveChangesAsync(cancellationToken);

            var catalogResult = await catalog.GetOrSynchronizeAsync(
                userSet.SetNumber, command.RefreshCatalog, cancellationToken);

            return catalogResult.IsSuccess
                ? UserSetDetails.From(userSet, catalogResult.Value)
                : catalogResult.Error;
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPut("sets/{id:guid}", async (
                    Guid id,
                    Command command,
                    ClaimsPrincipal principal,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(userId, id, command, ct);

                    return result.IsSuccess
                        ? Results.Ok(result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("UpdateUserSet")
                .WithTags("Sets")
                .Produces<UserSetDetails>()
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
