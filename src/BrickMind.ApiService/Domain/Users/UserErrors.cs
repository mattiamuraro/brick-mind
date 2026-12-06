using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Domain.Users;

public static class UserErrors
{
    public static readonly Error EmailAlreadyInUse =
        Error.Conflict("Users.EmailAlreadyInUse", "Esiste già un account registrato con questa email.");

    public static readonly Error InvalidCredentials =
        Error.Unauthorized("Users.InvalidCredentials", "Email o password non validi.");

    public static readonly Error LockedOut =
        Error.Unauthorized("Users.LockedOut", "Account temporaneamente bloccato per troppi tentativi falliti. Riprova più tardi.");

    public static readonly Error NotFound =
        Error.NotFound("Users.NotFound", "Utente non trovato.");
}
