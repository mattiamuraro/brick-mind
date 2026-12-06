using System.Security.Claims;
using BrickMind.ApiService.Domain.Sets;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Sets;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Sets;

/// <summary>
/// Registra un set nella collezione: i dati (nome, foto, pezzi, disponibilità) vengono
/// recuperati dal catalogo a partire dal solo numero del set.
/// </summary>
public static class CreateUserSet
{
    public sealed record Command(string SetNumber, int Quantity = 1, string? Notes = null);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.SetNumber)
                .NotEmpty()
                .Must(Domain.Sets.SetNumber.IsValid)
                .WithMessage("Numero di set non valido. Esempi: 75192 oppure 75192-1.");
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
            Command command,
            CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            SetNumber.TryNormalize(command.SetNumber, out var setNumber);

            if (await dbContext.UserSets.AnyAsync(s => s.UserId == userId && s.SetNumber == setNumber, cancellationToken))
            {
                return SetErrors.AlreadyInCollection(setNumber);
            }

            var catalogResult = await catalog.GetOrSynchronizeAsync(setNumber, forceRefresh: false, cancellationToken);
            if (catalogResult.IsFailure)
            {
                return catalogResult.Error;
            }

            var userSet = UserSet.Create(
                userId,
                setNumber,
                command.Quantity,
                command.Notes,
                timeProvider.GetUtcNow().UtcDateTime);

            dbContext.UserSets.Add(userSet);

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Doppio invio concorrente dello stesso set: vince il primo (indice univoco).
                return SetErrors.AlreadyInCollection(setNumber);
            }

            return UserSetDetails.From(userSet, catalogResult.Value);
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("sets", async (Command command, ClaimsPrincipal principal, Handler handler, CancellationToken ct) =>
                {
                    if (!principal.TryGetUserId(out var userId))
                    {
                        return Results.Unauthorized();
                    }

                    var result = await handler.HandleAsync(userId, command, ct);

                    return result.IsSuccess
                        ? Results.Created($"/api/sets/{result.Value.Id}", result.Value)
                        : result.ToProblemDetails();
                })
                .RequireAuthorization()
                .WithName("CreateUserSet")
                .WithTags("Sets")
                .Produces<UserSetDetails>(StatusCodes.Status201Created)
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict)
                .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
