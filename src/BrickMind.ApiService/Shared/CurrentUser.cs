namespace BrickMind.ApiService.Shared;

/// <summary>
/// Utente autenticato, da dichiarare come parametro degli endpoint (<c>CurrentUser user</c>) al posto di
/// leggere il claim dal <see cref="System.Security.Claims.ClaimsPrincipal"/> in ogni slice.
/// <para>
/// Gli endpoint che lo usano richiedono l'autenticazione (<c>RequireAuthorization</c>): una richiesta senza
/// cookie valido riceve 401 prima di arrivare qui. Il cookie emesso dall'API contiene sempre l'id
/// dell'utente; se mancasse il binding fallisce e la richiesta riceve 400.
/// </para>
/// </summary>
public readonly record struct CurrentUser(Guid Id)
{
    public static ValueTask<CurrentUser?> BindAsync(HttpContext context) =>
        ValueTask.FromResult(context.User.TryGetUserId(out var id) ? new CurrentUser(id) : (CurrentUser?)null);
}
