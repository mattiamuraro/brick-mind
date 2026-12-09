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

internal sealed record RetailPriceResponse(decimal Amount, string Currency, string Region, string Source);

internal sealed record CollectorPriceResponse(
    decimal? NewAverage,
    int NewSales,
    decimal? UsedAverage,
    int UsedSales,
    string Currency,
    string Source);

internal sealed record LoosePartsPriceResponse(decimal Amount, string Currency, int PartCount, int EstimatedPartCount, string Source);

internal sealed record SetPriceComparisonResponse(
    string SetNumber,
    RetailPriceResponse? Retail,
    CollectorPriceResponse? Collector,
    LoosePartsPriceResponse LooseParts);

internal sealed record CreatePlaygroundProjectRequest(string Idea, bool UseOwnedPartsOnly = false, bool HighlightMissingParts = false);

internal sealed record SendPlaygroundMessageRequest(string Content);

internal sealed record UpdatePlaygroundProjectRequest(string Title, bool UseOwnedPartsOnly, bool HighlightMissingParts);

internal sealed record PlaygroundMessageResponse(Guid Id, string Role, string Content, DateTime CreatedAtUtc);

internal sealed record DesignDraftResponse(
    string Title,
    string Summary,
    List<string> Features,
    string? Dimensions,
    int EstimatedPartCount,
    List<string> Colors);

internal sealed record BuildPartResponse(
    string PartNumber,
    string Name,
    string ColorName,
    string? ColorRgb,
    string? ImageUrl,
    int Quantity,
    long? OwnedQuantity,
    int? MissingQuantity);

internal sealed record BuildStepResponse(int Number, string Title, string Instructions, List<BuildPartResponse> Parts);

internal sealed record PartAvailabilityResponse(int RequiredPartCount, int MissingPartCount, int MissingLineCount);

internal sealed record BuildResponse(
    string Title,
    string Description,
    string? Dimensions,
    string? Difficulty,
    int PartCount,
    List<BuildPartResponse> Parts,
    List<BuildStepResponse> Steps,
    PartAvailabilityResponse? Availability,
    bool HasModel,
    List<string> Warnings);

internal sealed record PlaygroundJobResponse(string Kind, string State, string? Error, DateTime RequestedAtUtc, int? JobsAhead);

internal sealed record PlaygroundJobSummaryResponse(string Kind, string State);

internal sealed record PlaygroundJobItemResponse(
    Guid ProjectId,
    string Title,
    string Kind,
    string State,
    string? Error,
    DateTime RequestedAtUtc,
    int? JobsAhead);

internal sealed record PlaygroundJobListResponse(List<PlaygroundJobItemResponse> Items, string Version);

internal sealed record PlaygroundProjectResponse(
    Guid Id,
    string Title,
    string Status,
    bool UseOwnedPartsOnly,
    bool HighlightMissingParts,
    bool IsReadyForDraft,
    int DraftVersion,
    int PreviewVersion,
    int PartCount,
    string? CoverColorRgb,
    bool CanSendMessages,
    List<PlaygroundMessageResponse> Messages,
    DesignDraftResponse? Draft,
    BuildResponse? Build,
    PlaygroundJobResponse? Job,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

internal sealed record PlaygroundProjectListItemResponse(
    Guid Id,
    string Title,
    string Status,
    int PartCount,
    int DraftVersion,
    int PreviewVersion,
    string? CoverColorRgb,
    bool UseOwnedPartsOnly,
    PlaygroundJobSummaryResponse? Job,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

internal sealed record PlaygroundProjectListResponse(
    List<PlaygroundProjectListItemResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);
