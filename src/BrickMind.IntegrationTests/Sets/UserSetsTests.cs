namespace BrickMind.IntegrationTests.Sets;

public class UserSetsTests
{
    [Test]
    public async Task Create_Get_Update_Delete_RoundTrip()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var create = await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10002", 2, "Regalo"));
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created), await create.Content.ReadAsStringAsync());
        var created = (await create.Content.ReadFromJsonAsync<UserSetResponse>())!;
        Assert.Multiple(() =>
        {
            Assert.That(create.Headers.Location?.ToString(), Is.EqualTo($"/api/sets/{created.Id}"));
            Assert.That(created.Set.SetNumber, Is.EqualTo("10002-1"));
            Assert.That(created.Set.IsAvailable, Is.False);
            Assert.That(created.Quantity, Is.EqualTo(2));
        });

        var fetched = await client.GetFromJsonAsync<UserSetResponse>($"/api/sets/{created.Id}");
        Assert.That(fetched!.Set.Parts, Is.Not.Empty);

        var update = await client.PutAsJsonAsync($"/api/sets/{created.Id}", new UpdateUserSetRequest(3, "  ", RefreshCatalog: true));
        var updated = await update.Content.ReadFromJsonAsync<UserSetResponse>();
        Assert.Multiple(() =>
        {
            Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(updated!.Quantity, Is.EqualTo(3));
            Assert.That(updated.Notes, Is.Null);
        });

        var delete = await client.DeleteAsync($"/api/sets/{created.Id}");
        var afterDelete = await client.GetAsync($"/api/sets/{created.Id}");
        Assert.Multiple(() =>
        {
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(afterDelete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task Create_SameSetTwice_Returns409()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10003"));
        var second = await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10003-1"));

        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Create_UnknownSet_Returns404()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("99999"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task List_AppliesServerSideFilters()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        foreach (var setNumber in new[] { "10001", "10002", "10003", "10004" })
        {
            var r = await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest(setNumber));
            Assert.That(r.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        async Task<UserSetListResponse> ListAsync(string query) =>
            (await client.GetFromJsonAsync<UserSetListResponse>($"/api/sets{query}"))!;

        var all = await ListAsync("");
        var byNumber = await ListAsync("?setNumber=10003");
        var byName = await ListAsync("?name=castle");
        var byParts = await ListAsync("?minParts=800&maxParts=1300&sort=parts");
        var available = await ListAsync("?isAvailable=true&sort=name");
        var notAvailable = await ListAsync("?isAvailable=false");
        var paged = await ListAsync("?sort=-parts&page=2&pageSize=3");

        Assert.Multiple(() =>
        {
            Assert.That(all.TotalCount, Is.EqualTo(4));
            Assert.That(all.PartsRange, Is.EqualTo(new PartsRangeResponse(320, 2300)));
            Assert.That(byNumber.Items.Select(i => i.SetNumber), Is.EqualTo(new[] { "10003-1" }));
            Assert.That(byName.Items.Select(i => i.SetNumber), Is.EqualTo(new[] { "10002-1" }));
            Assert.That(byParts.Items.Select(i => i.SetNumber), Is.EqualTo(new[] { "10004-1", "10001-1" }));
            Assert.That(available.Items.Select(i => i.SetNumber), Is.EqualTo(new[] { "10003-1", "10001-1" }));
            Assert.That(notAvailable.Items.Select(i => i.SetNumber), Is.EqualTo(new[] { "10002-1" }));
            Assert.That(paged.TotalCount, Is.EqualTo(4));
            Assert.That(paged.Items.Select(i => i.SetNumber), Is.EqualTo(new[] { "10003-1" }));
            // Il range dello slider riguarda tutta la collezione, non il risultato filtrato.
            Assert.That(byName.PartsRange, Is.EqualTo(new PartsRangeResponse(320, 2300)));
        });
    }

    [Test]
    public async Task List_InvalidRange_Returns400()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.GetAsync("/api/sets?minParts=500&maxParts=100");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Sets_AreIsolatedBetweenUsers()
    {
        using var owner = AspireAppFixture.CreateApiClient();
        using var other = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(owner);
        await TestUsers.RegisterAndLoginAsync(other);

        var created = await (await owner.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10001")))
            .Content.ReadFromJsonAsync<UserSetResponse>();

        var list = await other.GetFromJsonAsync<UserSetListResponse>("/api/sets");
        var get = await other.GetAsync($"/api/sets/{created!.Id}");
        var update = await other.PutAsJsonAsync($"/api/sets/{created.Id}", new UpdateUserSetRequest(5, null));
        var delete = await other.DeleteAsync($"/api/sets/{created.Id}");

        Assert.Multiple(() =>
        {
            Assert.That(list!.TotalCount, Is.Zero);
            Assert.That(list.PartsRange, Is.Null);
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task Endpoints_RequireAuthentication()
    {
        using var client = AspireAppFixture.CreateApiClient();
        var id = Guid.NewGuid();

        HttpResponseMessage[] responses =
        [
            await client.GetAsync("/api/sets"),
            await client.GetAsync($"/api/sets/{id}"),
            await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10001")),
            await client.PutAsJsonAsync($"/api/sets/{id}", new UpdateUserSetRequest(1, null)),
            await client.DeleteAsync($"/api/sets/{id}")
        ];

        Assert.That(responses.Select(r => r.StatusCode), Is.All.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Create_InvalidData_Returns400WithFieldErrors()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("75 192", 0));
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem!.Errors!.Keys, Is.SupersetOf(new[] { "SetNumber", "Quantity" }));
        });
    }

    [Test]
    public async Task Update_InvalidQuantity_Returns400AndKeepsData()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        var created = await (await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10001", 2)))
            .Content.ReadFromJsonAsync<UserSetResponse>();

        var update = await client.PutAsJsonAsync($"/api/sets/{created!.Id}", new UpdateUserSetRequest(1000, null));
        var after = await client.GetFromJsonAsync<UserSetResponse>($"/api/sets/{created.Id}");

        Assert.Multiple(() =>
        {
            Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(after!.Quantity, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Delete_KeepsCatalogDataForOtherUsers()
    {
        using var owner = AspireAppFixture.CreateApiClient();
        using var other = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(owner);
        await TestUsers.RegisterAndLoginAsync(other);
        var mine = await (await owner.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10002")))
            .Content.ReadFromJsonAsync<UserSetResponse>();
        var theirs = await (await other.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10002")))
            .Content.ReadFromJsonAsync<UserSetResponse>();

        await owner.DeleteAsync($"/api/sets/{mine!.Id}");
        var stillThere = await other.GetFromJsonAsync<UserSetResponse>($"/api/sets/{theirs!.Id}");

        Assert.That(stillThere!.Set.Parts, Is.Not.Empty);
    }
}
