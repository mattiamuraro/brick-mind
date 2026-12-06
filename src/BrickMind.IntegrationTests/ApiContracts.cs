namespace BrickMind.IntegrationTests;

// Contratti HTTP visti dal client: duplicati volutamente per non dipendere dai tipi interni dell'API.
internal sealed record RegisterRequest(string Email, string Password, string DisplayName);

internal sealed record LoginRequest(string Email, string Password, bool RememberMe = false);

internal sealed record UserResponse(Guid Id, string Email, string DisplayName);

internal sealed record DashboardResponse(string DisplayName, DateTime MemberSinceUtc, DashboardPartStats Parts);

internal sealed record DashboardPartStats(
    long Total,
    List<DashboardTopPart> Top,
    double EstimatedWeightGrams,
    double EstimatedStackHeightMeters,
    decimal EstimatedValueEur);

internal sealed record DashboardTopPart(
    string PartNumber,
    string Name,
    string ColorName,
    string? ColorRgb,
    string? ImageUrl,
    long Quantity);

internal sealed record ProblemResponse(
    string? Title,
    string? Detail,
    int? Status,
    string? Code,
    Dictionary<string, string[]>? Errors);

internal static class TestUsers
{
    public const string ValidPassword = "Password123";

    /// <summary>Email unica per test: i test non condividono stato sul database.</summary>
    public static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    public static async Task<RegisterRequest> RegisterAsync(HttpClient client, string displayName = "Mario")
    {
        var request = new RegisterRequest(UniqueEmail(), ValidPassword, displayName);
        var response = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
        return request;
    }

    public static async Task<RegisterRequest> RegisterAndLoginAsync(HttpClient client, string displayName = "Mario")
    {
        var user = await RegisterAsync(client, displayName);
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, user.Password));
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK), await login.Content.ReadAsStringAsync());
        return user;
    }
}

internal sealed record CatalogSetPartResponse(
    string PartNumber,
    string Name,
    string ColorName,
    string? ColorRgb,
    int Quantity,
    bool IsSpare,
    string? ImageUrl);

internal sealed record CatalogSetResponse(
    string SetNumber,
    string Name,
    int? Year,
    int NumParts,
    string? ImageUrl,
    bool? IsAvailable,
    DateTime LastSyncedUtc,
    List<string> Images,
    List<CatalogSetPartResponse> Parts);

internal sealed record CreateUserSetRequest(string SetNumber, int Quantity = 1, string? Notes = null);

internal sealed record UpdateUserSetRequest(int Quantity, string? Notes, bool RefreshCatalog = false);

internal sealed record UserSetResponse(
    Guid Id,
    int Quantity,
    string? Notes,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    CatalogSetResponse Set);

internal sealed record UserSetListItemResponse(
    Guid Id,
    string SetNumber,
    string Name,
    int? Year,
    int NumParts,
    string? ImageUrl,
    bool? IsAvailable,
    int Quantity,
    DateTime CreatedAtUtc);

internal sealed record PartsRangeResponse(int Min, int Max);

internal sealed record UserSetListResponse(
    List<UserSetListItemResponse> Items,
    int TotalCount,
    int Page,
    int PageSize,
    PartsRangeResponse? PartsRange);
