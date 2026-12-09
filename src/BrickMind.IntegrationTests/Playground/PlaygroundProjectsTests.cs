namespace BrickMind.IntegrationTests.Playground;

/// <summary>
/// Il fixture configura il progettista "Sample": fa una domanda, propone la bozza dal secondo messaggio
/// dell'utente e descrive una casetta (o un blocco nel colore più abbondante della collezione, se richiesto).
/// Pezzi, passi, immagini e file LDraw li produce il vero motore di costruzione Python.
/// </summary>
public class PlaygroundProjectsTests
{
    private const string Projects = "/api/playground/projects";

    private static async Task<PlaygroundProjectResponse> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body = null,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(expected), await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PlaygroundProjectResponse>())!;
    }

    /// <summary>
    /// Segue il lavoro del portale in background come fa il client, finché non termina (o non riesce).
    /// </summary>
    private static async Task<PlaygroundProjectResponse> WaitAsync(HttpClient client, Guid id)
    {
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (true)
        {
            var project = await SendAsync(client, HttpMethod.Get, $"{Projects}/{id}");
            if (project.Job is null or { State: "failed" })
            {
                return project;
            }

            Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "il portale non ha terminato in tempo");
            await Task.Delay(200);
        }
    }

    /// <summary>
    /// Richiesta al portale (messaggio, bozza o progetto completo): risponde subito (202) con il lavoro in coda,
    /// poi si attende che il portale termini.
    /// </summary>
    private static async Task<PlaygroundProjectResponse> AskAsync(HttpClient client, Guid id, string action, object? body = null)
    {
        var accepted = await SendAsync(client, HttpMethod.Post, $"{Projects}/{id}/{action}", body, HttpStatusCode.Accepted);
        Assert.That(accepted.Job?.State, Is.AnyOf("queued", "running"), "la richiesta risponde subito");
        Assert.That(accepted.CanSendMessages, Is.False, "un lavoro alla volta");

        var done = await WaitAsync(client, id);
        Assert.That(done.Job, Is.Null, done.Job?.Error);
        return done;
    }

    /// <summary>Crea il progetto e attende la prima risposta del portale.</summary>
    private static async Task<PlaygroundProjectResponse> CreateAsync(HttpClient client, CreatePlaygroundProjectRequest request)
    {
        var created = await SendAsync(client, HttpMethod.Post, Projects, request, HttpStatusCode.Created);
        return await WaitAsync(client, created.Id);
    }

    /// <summary>Porta un progetto appena creato fino al progetto completo.</summary>
    private static async Task<PlaygroundProjectResponse> CompleteAsync(HttpClient client, Guid id)
    {
        await AskAsync(client, id, "messages", new SendPlaygroundMessageRequest("Grande, rosso e nero."));
        await AskAsync(client, id, "draft");
        return await AskAsync(client, id, "build");
    }

    [Test]
    public async Task Conversation_Draft_Refinement_Build_RoundTrip()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var create = await client.PostAsJsonAsync(Projects, new CreatePlaygroundProjectRequest("Una casetta sull'albero"));
        var created = (await create.Content.ReadFromJsonAsync<PlaygroundProjectResponse>())!;
        Assert.Multiple(() =>
        {
            Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(create.Headers.Location?.ToString(), Is.EqualTo($"{Projects}/{created.Id}"));
            Assert.That(created.Status, Is.EqualTo("ideation"));
            Assert.That(created.Title, Is.EqualTo("Una casetta sull'albero"));
            Assert.That(created.Messages.Select(m => m.Role), Is.EqualTo(new[] { "user" }), "il portale risponde in background");
            Assert.That(created.Job?.Kind, Is.EqualTo("reply"));
        });

        var first = await WaitAsync(client, created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(first.Job, Is.Null);
            Assert.That(first.Messages.Select(m => m.Role), Is.EqualTo(new[] { "user", "assistant" }));
            Assert.That(first.IsReadyForDraft, Is.False);
            Assert.That(first.CanSendMessages, Is.True);
            Assert.That(first.PreviewVersion, Is.Zero, "idea ancora vaga: nessuna anteprima");
        });

        var noPreview = await client.GetAsync($"{Projects}/{created.Id}/preview/image?v=0");
        Assert.That(noPreview.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var answered = await AskAsync(client, created.Id, "messages", new SendPlaygroundMessageRequest("Piccola, marrone e verde."));
        Assert.That(answered.IsReadyForDraft, Is.True, "il portale propone la bozza");
        Assert.That(answered.PreviewVersion, Is.EqualTo(1), "con l'idea chiara arriva l'anteprima");

        // L'anteprima è disegnata dal motore di costruzione a partire dallo schizzo del portale.
        var preview = await client.GetAsync($"{Projects}/{created.Id}/preview/image?v={answered.PreviewVersion}");
        Assert.Multiple(async () =>
        {
            Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(preview.Content.Headers.ContentType!.MediaType, Is.EqualTo("image/svg+xml"));
            Assert.That(await preview.Content.ReadAsStringAsync(), Does.StartWith("<svg").And.Contain("anteprima"));
        });

        var draft = await AskAsync(client, created.Id, "draft");
        Assert.Multiple(() =>
        {
            Assert.That(draft.Status, Is.EqualTo("draft"));
            Assert.That(draft.DraftVersion, Is.EqualTo(1));
            Assert.That(draft.PreviewVersion, Is.EqualTo(2), "la bozza arriva con il suo schizzo");
            Assert.That(draft.Draft!.Summary, Does.Contain("casetta sull'albero"));
            Assert.That(draft.Messages[^1].Content, Does.StartWith("Ecco la bozza n. 1"));
        });

        var refined = await AskAsync(client, created.Id, "messages", new SendPlaygroundMessageRequest("Aggiungi una scala di corda"));
        Assert.Multiple(() =>
        {
            Assert.That(refined.DraftVersion, Is.EqualTo(2));
            Assert.That(refined.Draft!.Features, Does.Contain("Modifica richiesta: Aggiungi una scala di corda"));
        });

        var built = await AskAsync(client, created.Id, "build");
        Assert.Multiple(() =>
        {
            Assert.That(built.Status, Is.EqualTo("completed"));
            Assert.That(built.CanSendMessages, Is.False);
            Assert.That(built.Build!.HasModel, Is.True);
            Assert.That(built.Build.Warnings, Is.Empty, "la casetta è costruibile senza adattamenti");
            Assert.That(built.Build.Steps.Select(s => s.Number), Is.EqualTo(Enumerable.Range(1, built.Build.Steps.Count)));
            Assert.That(built.Build.Steps[0].Title, Is.EqualTo("Base"));
            Assert.That(built.Build.Steps.Skip(1).Select(s => s.Title), Has.All.StartsWith("Strato"));
            Assert.That(built.PartCount, Is.EqualTo(built.Build.PartCount));
            Assert.That(built.Build.Parts.Sum(p => p.Quantity), Is.EqualTo(built.Build.PartCount));
            Assert.That(built.Build.Steps.Sum(s => s.Parts.Sum(p => p.Quantity)), Is.EqualTo(built.Build.PartCount));
            // Solo combinazioni reali pezzo/colore: mattoncini bianchi per i muri, rossi per il tetto, base verde.
            Assert.That(built.Build.Parts.Select(p => p.ColorName).Distinct(), Is.EquivalentTo(new[] { "White", "Red", "Green" }));
            Assert.That(built.Build.Parts.Where(p => p.ColorName != "Green").Select(p => p.Name), Has.All.StartsWith("Brick"));
            Assert.That(built.Build.Parts.Single(p => p.ColorName == "Green").Name, Does.StartWith("Plate"));
            // Il tetto è fatto di tegole 45° e chiuso dai colmi (sotto può avere mattoncini di struttura).
            Assert.That(built.Build.Parts.Where(p => p.ColorName == "Red").Select(p => p.Name),
                Has.Some.StartsWith("Brick Sloped 45°").And.Some.Contains("Double"));
            Assert.That(built.Build.Parts.All(p => p.ColorRgb is { Length: 6 }), Is.True);
            Assert.That(built.Build.Dimensions, Does.StartWith("8 x 6 bottoncini"));
            Assert.That(built.Build.Availability, Is.Null, "confronto con la collezione non richiesto");
        });

        // Immagine del modello finito e di un passo, e file LDraw con un pezzo per riga e un passo per STEP.
        var image = await client.GetAsync($"{Projects}/{created.Id}/build/image?step=2");
        var svg = await image.Content.ReadAsStringAsync();
        var model = await client.GetAsync($"{Projects}/{created.Id}/build/model.ldr");
        var ldraw = await model.Content.ReadAsStringAsync();
        var missingStep = await client.GetAsync($"{Projects}/{created.Id}/build/image?step=999");
        Assert.Multiple(() =>
        {
            Assert.That(image.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(image.Content.Headers.ContentType!.MediaType, Is.EqualTo("image/svg+xml"));
            Assert.That(image.Headers.CacheControl!.Private, Is.True);
            Assert.That(svg, Does.StartWith("<svg").And.Contain("passo 2"));
            Assert.That(model.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(model.Content.Headers.ContentDisposition!.FileNameStar ?? model.Content.Headers.ContentDisposition.FileName,
                Does.Contain("una-casetta-sullalbero.ldr"));
            Assert.That(ldraw.Split('\n').Count(l => l.StartsWith("1 ")), Is.EqualTo(built.Build!.PartCount));
            Assert.That(ldraw.Split('\n').Count(l => l == "0 STEP"), Is.EqualTo(built.Build.Steps.Count));
            Assert.That(missingStep.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });

        var afterCompletion = await client.PostAsJsonAsync($"{Projects}/{created.Id}/messages", new SendPlaygroundMessageRequest("Ancora"));
        Assert.That(afterCompletion.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task HighlightMissingParts_ComparesBuildWithCollection()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        // Set 10001 del catalogo Sample: mattoncini 2x4 rossi e piastre 2x4 nere in abbondanza.
        var set = await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10001"));
        Assert.That(set.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var project = await CreateAsync(client, new CreatePlaygroundProjectRequest("Un muretto", HighlightMissingParts: true));
        var built = await CompleteAsync(client, project.Id);

        // La casetta usa mattoncini bianchi e rossi lunghi e una piastra verde: il set 10001 non li contiene.
        var build = built.Build!;
        Assert.Multiple(() =>
        {
            Assert.That(build.Parts.All(p => p.MissingQuantity == p.Quantity - p.OwnedQuantity), Is.True);
            Assert.That(build.Availability!.RequiredPartCount, Is.EqualTo(build.PartCount));
            Assert.That(build.Availability.MissingPartCount, Is.EqualTo(build.Parts.Sum(p => p.MissingQuantity)));
            Assert.That(build.Availability.MissingLineCount, Is.EqualTo(build.Parts.Count(p => p.MissingQuantity > 0)));
            Assert.That(build.Availability.MissingPartCount, Is.GreaterThan(0));
        });

        // L'evidenziazione si può spegnere anche dopo il completamento.
        var updated = await SendAsync(client, HttpMethod.Put, $"{Projects}/{project.Id}",
            new UpdatePlaygroundProjectRequest(built.Title, UseOwnedPartsOnly: false, HighlightMissingParts: false));
        Assert.That(updated.Build!.Availability, Is.Null);
    }

    [Test]
    public async Task UseOwnedPartsOnly_BuildsWithCollectionParts()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        await client.PostAsJsonAsync("/api/sets", new CreateUserSetRequest("10002"));

        var project = await CreateAsync(client, new CreatePlaygroundProjectRequest("Qualcosa con i miei pezzi", UseOwnedPartsOnly: true));
        var built = await CompleteAsync(client, project.Id);

        Assert.Multiple(() =>
        {
            Assert.That(built.UseOwnedPartsOnly, Is.True);
            Assert.That(built.Build!.Parts, Is.Not.Empty);
            Assert.That(built.Build.Availability!.MissingPartCount, Is.Zero);
            Assert.That(built.Build.Parts.All(p => p.OwnedQuantity >= p.Quantity), Is.True);
            // Solo pezzi del set 10002: mattoncini 2 x 4 rossi e la piastra 2 x 4 nera come base.
            Assert.That(built.Build.Parts.Select(p => p.PartNumber), Is.SubsetOf(new[] { "3001", "3020", "3023" }));
        });

        var unlock = await client.PutAsJsonAsync($"{Projects}/{project.Id}",
            new UpdatePlaygroundProjectRequest(built.Title, UseOwnedPartsOnly: false, HighlightMissingParts: true));
        Assert.That(unlock.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task List_FiltersByStatusAndTitle_AndIsolatesUsers()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        var castle = await CreateAsync(client, new CreatePlaygroundProjectRequest("Castello medievale"));
        await CreateAsync(client, new CreatePlaygroundProjectRequest("Astronave"));
        await CompleteAsync(client, castle.Id);

        using var other = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(other, "Luigi");
        await CreateAsync(other, new CreatePlaygroundProjectRequest("Castello di Luigi"));

        async Task<PlaygroundProjectListResponse> ListAsync(string query) =>
            (await client.GetFromJsonAsync<PlaygroundProjectListResponse>($"{Projects}{query}"))!;

        var all = await ListAsync("");
        var completed = await ListAsync("?status=completed");
        var byTitle = await ListAsync("?title=astro");
        var paged = await ListAsync("?sort=title&page=2&pageSize=1");
        var invalid = await client.GetAsync($"{Projects}?status=archived");

        Assert.Multiple(() =>
        {
            Assert.That(all.TotalCount, Is.EqualTo(2));
            Assert.That(all.Items[0].Id, Is.EqualTo(castle.Id), "il più recente in cima");
            Assert.That(completed.Items.Single().Status, Is.EqualTo("completed"));
            Assert.That(completed.Items.Single().PartCount, Is.GreaterThan(0));
            Assert.That(byTitle.Items.Single().Title, Is.EqualTo("Astronave"));
            Assert.That(paged.Items.Single().Title, Is.EqualTo("Castello medievale"));
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        });
    }

    [Test]
    public async Task Build_WithoutDraft_Returns409()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        var project = await CreateAsync(client, new CreatePlaygroundProjectRequest("Un treno"));

        var response = await client.PostAsync($"{Projects}/{project.Id}/build", null);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(problem!.Code, Is.EqualTo("Playground.DraftRequired"));
        });
    }

    [Test]
    public async Task Jobs_NothingToCancelOrRetry_WhenThePortalIsIdle()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        var project = await CreateAsync(client, new CreatePlaygroundProjectRequest("Un mulino"));

        var cancel = await client.DeleteAsync($"{Projects}/{project.Id}/job");
        var retry = await client.PostAsync($"{Projects}/{project.Id}/job/retry", null);
        var jobs = await client.GetFromJsonAsync<PlaygroundJobListResponse>("/api/playground/jobs");

        Assert.Multiple(async () =>
        {
            Assert.That(cancel.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That((await cancel.Content.ReadFromJsonAsync<ProblemResponse>())!.Code, Is.EqualTo("Playground.NoJob"));
            Assert.That(retry.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(jobs!.Items, Is.Empty);
        });
    }

    [Test]
    public async Task Jobs_WithTheKnownVersion_AnswerAsSoonAsThePortalFinishes()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        var project = await CreateAsync(client, new CreatePlaygroundProjectRequest("Un ponte"));
        var idle = (await client.GetFromJsonAsync<PlaygroundJobListResponse>("/api/playground/jobs"))!;

        // In attesa del prossimo cambiamento: arriva con la richiesta di un messaggio e poi con la risposta.
        var waiting = client.GetFromJsonAsync<PlaygroundJobListResponse>($"/api/playground/jobs?after={idle.Version}");
        await Task.Delay(300);
        Assert.That(waiting.IsCompleted, Is.False, "senza cambiamenti la risposta attende");

        await SendAsync(client, HttpMethod.Post, $"{Projects}/{project.Id}/messages",
            new SendPlaygroundMessageRequest("Lungo e grigio."), HttpStatusCode.Accepted);
        var changed = (await waiting.WaitAsync(TimeSpan.FromSeconds(10)))!;

        Assert.That(changed.Version, Is.Not.EqualTo(idle.Version));
        await WaitAsync(client, project.Id);
    }

    [Test]
    public async Task Update_Rename_And_Delete()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);
        var project = await CreateAsync(client, new CreatePlaygroundProjectRequest("Un faro"));

        var renamed = await SendAsync(client, HttpMethod.Put, $"{Projects}/{project.Id}",
            new UpdatePlaygroundProjectRequest("  Faro sulla scogliera ", UseOwnedPartsOnly: true, HighlightMissingParts: true));
        var delete = await client.DeleteAsync($"{Projects}/{project.Id}");
        var afterDelete = await client.GetAsync($"{Projects}/{project.Id}");

        Assert.Multiple(() =>
        {
            Assert.That(renamed.Title, Is.EqualTo("Faro sulla scogliera"));
            Assert.That(renamed.UseOwnedPartsOnly, Is.True);
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(afterDelete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task Create_EmptyIdea_Returns400()
    {
        using var client = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(client);

        var response = await client.PostAsJsonAsync(Projects, new CreatePlaygroundProjectRequest("   "));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task OtherUsersProject_Returns404()
    {
        using var owner = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(owner);
        var project = await CreateAsync(owner, new CreatePlaygroundProjectRequest("Segreto"));

        using var intruder = AspireAppFixture.CreateApiClient();
        await TestUsers.RegisterAndLoginAsync(intruder, "Wario");

        var get = await intruder.GetAsync($"{Projects}/{project.Id}");
        var message = await intruder.PostAsJsonAsync($"{Projects}/{project.Id}/messages", new SendPlaygroundMessageRequest("ciao"));
        var delete = await intruder.DeleteAsync($"{Projects}/{project.Id}");

        Assert.Multiple(() =>
        {
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(message.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task Anonymous_Returns401()
    {
        using var client = AspireAppFixture.CreateApiClient();

        var response = await client.GetAsync(Projects);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
