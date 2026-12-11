using BrickMind.ApiService.Domain.Parts;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Parts;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Features.Parts;

/// <summary>
/// Imposta quanti pezzi sfusi di un pezzo, in un colore, possiede l'utente (oltre a quelli nei set).
/// Zero li rimuove. Restituisce il posseduto aggiornato per quel colore.
/// </summary>
public static class SetLoosePartQuantity
{
    public sealed record Command(int Quantity);

    public sealed record Response(string PartNumber, int ColorId, GetPart.Owned Owned);

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Quantity).InclusiveBetween(0, UserPart.MaxQuantity);
        }
    }

    public sealed class Handler(AppDbContext dbContext, IValidator<Command> validator, TimeProvider timeProvider)
    {
        public async Task<Result<Response>> HandleAsync(
            Guid userId,
            string partNumber,
            int colorId,
            Command command,
            CancellationToken cancellationToken)
        {
            var validation = await validator.ValidateAsync(command, cancellationToken);
            if (!validation.IsValid)
            {
                return Error.Validation(validation.Errors);
            }

            if (!PartNumbers.IsValid(partNumber))
            {
                return PartErrors.NotFound(partNumber);
            }

            var color = await dbContext.CatalogPartColors
                .AsNoTracking()
                .Where(c => c.PartNumber == partNumber && c.ColorId == colorId)
                .Select(c => new { c.PartNumber, ColorName = c.Color!.Name })
                .SingleOrDefaultAsync(cancellationToken);
            if (color is null)
            {
                return PartErrors.ColorNotFound(partNumber, colorId);
            }

            var now = timeProvider.GetUtcNow().UtcDateTime;
            var loose = await dbContext.UserParts.SingleOrDefaultAsync(
                p => p.UserId == userId && p.PartNumber == color.PartNumber && p.ColorId == colorId, cancellationToken);

            if (command.Quantity == 0)
            {
                if (loose is not null)
                {
                    dbContext.UserParts.Remove(loose);
                }
            }
            else if (loose is null)
            {
                dbContext.UserParts.Add(UserPart.Create(userId, color.PartNumber, colorId, command.Quantity, now));
            }
            else
            {
                loose.SetQuantity(command.Quantity, now);
            }

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException) when (loose is null && command.Quantity > 0)
            {
                // Doppio invio in parallelo: la riga esiste già, si aggiorna quella.
                dbContext.ChangeTracker.Clear();
                var existing = await dbContext.UserParts.SingleAsync(
                    p => p.UserId == userId && p.PartNumber == color.PartNumber && p.ColorId == colorId, cancellationToken);
                existing.SetQuantity(command.Quantity, now);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var inSets = (await PartOwnership.InSetsByColorAsync(dbContext, userId, color.PartNumber, cancellationToken))
                .Where(q => string.Equals(q.ColorName, color.ColorName, StringComparison.OrdinalIgnoreCase))
                .Sum(q => q.Quantity);

            return new Response(color.PartNumber, colorId, new GetPart.Owned(inSets, command.Quantity, inSets + command.Quantity));
        }
    }

    public sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPut("parts/{partNumber}/colors/{colorId:int}/loose", async (
                    string partNumber,
                    int colorId,
                    Command command,
                    CurrentUser user,
                    Handler handler,
                    CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(user.Id, partNumber, colorId, command, ct);

                    return result.ToHttpResult(value => Results.Ok(value));
                })
                .RequireAuthorization()
                .WithName("SetLoosePartQuantity")
                .WithTags("Parts")
                .Produces<Response>()
                .ProducesValidationProblem()
                .ProducesProblem(StatusCodes.Status404NotFound);
        }
    }
}
