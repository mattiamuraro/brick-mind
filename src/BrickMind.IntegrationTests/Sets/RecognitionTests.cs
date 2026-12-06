using System.Net.Http.Headers;

namespace BrickMind.IntegrationTests.Sets;

/// <summary>
/// Il fixture configura il riconoscitore "Sample" (propone 10001, 99999, 10001-1, 10003-1) e il catalogo "Sample".
/// </summary>
public class RecognitionTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    private static MultipartFormDataContent Photo(string mediaType = "image/jpeg", byte[]? bytes = null)
    {
        var file = new ByteArrayContent(bytes ?? Jpeg);
        file.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return new MultipartFormDataContent { { file, "image", "photo.jpg" } };
    }

    [Test]
    public async Task Recognize_ReturnsCatalogCandidatesWithoutSaving()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsync("/api/recognition/sets", Photo());
        var body = await response.Content.ReadFromJsonAsync<RecognitionResponse>();
        var collection = await client.GetFromJsonAsync<UserSetListResponse>("/api/sets");

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body!.Candidates.Select(c => c.SetNumber), Is.EqualTo(new[] { "10001-1", "10003-1" }));
            Assert.That(body.Candidates[0].Name, Is.EqualTo("Sample Space Shuttle"));
            Assert.That(body.Candidates[0].MatchedBy, Is.EqualTo("number"));
            Assert.That(body.Unmatched, Is.EqualTo(new[] { "99999-1" }));
            Assert.That(collection!.TotalCount, Is.Zero);
        });
    }

    [Test]
    public async Task Recognize_FlagsSetsAlreadyInCollection()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        var created = await client.PostAsJsonAsync("/api/sets", new { setNumber = "10003", quantity = 1 });
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var body = await (await client.PostAsync("/api/recognition/sets", Photo()))
            .Content.ReadFromJsonAsync<RecognitionResponse>();

        Assert.That(
            body!.Candidates.ToDictionary(c => c.SetNumber, c => c.IsInCollection),
            Is.EqualTo(new Dictionary<string, bool> { ["10001-1"] = false, ["10003-1"] = true }));
    }

    [Test]
    public async Task Recognize_UnsupportedFormat_Returns400()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsync("/api/recognition/sets", Photo("image/gif"));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem!.Errors, Does.ContainKey("image"));
        });
    }

    [TestCase(10 * 1024 * 1024 + 1)]
    [TestCase(12 * 1024 * 1024)]
    public async Task Recognize_ImageOver10MB_Returns400(int size)
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsync("/api/recognition/sets", Photo(bytes: new byte[size]));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem!.Errors, Does.ContainKey("image"));
        });
    }

    [Test]
    public async Task Recognize_ChunkedUploadOverLimit_Returns400()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        // Senza Content-Length il limite scatta durante la lettura del form multipart.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/recognition/sets") { Content = Photo(bytes: new byte[12 * 1024 * 1024]) };
        request.Headers.TransferEncodingChunked = true;
        var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Recognize_NotMultipart_Returns415()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsJsonAsync("/api/recognition/sets", new { image = "x" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
    }

    [Test]
    public async Task Recognize_WithoutImage_Returns400()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsync("/api/recognition/sets", new MultipartFormDataContent { { new StringContent("x"), "other" } });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Recognize_Anonymous_Returns401()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.PostAsync("/api/recognition/sets", Photo());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Recognize_ThroughWebProxy_ForwardsMultipartUpload()
    {
        using var client = AspireAppFixture.CreateWebClient();
        var user = await TestUsers.RegisterAsync(client, "Luigi");
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.Email, user.Password));
        var authCookie = login.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("brickmind.auth="))
            .Split(';')[0];

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/recognition/sets") { Content = Photo() };
        request.Headers.Add("Cookie", authCookie);
        var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
    }
}

internal sealed record RecognitionCandidateResponse(
    string SetNumber,
    string Name,
    int? Year,
    int NumParts,
    string? ImageUrl,
    bool? IsAvailable,
    double Confidence,
    string MatchedBy,
    bool IsInCollection);

internal sealed record RecognitionResponse(
    List<RecognitionCandidateResponse> Candidates,
    List<string> Unmatched,
    string? Description);
