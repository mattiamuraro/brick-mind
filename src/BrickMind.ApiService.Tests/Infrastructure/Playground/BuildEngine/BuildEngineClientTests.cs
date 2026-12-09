using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Infrastructure.Playground.BuildEngine;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Infrastructure.Playground.BuildEngine;

public class BuildEngineClientTests
{
    private const string BaseUrl = "http://buildengine/";

    private static readonly EngineBuildRequest Request = new(
        "Faro", FakeBuildDesigner.Model.Scene, [new EngineInventoryItem("3001", "Red", 4)]);

    private StubHttpMessageHandler _handler = null!;

    [SetUp]
    public void SetUp() => _handler = new StubHttpMessageHandler();

    [TearDown]
    public void TearDown() => _handler.Dispose();

    private BuildEngineClient Client() =>
        new(new HttpClient(_handler) { BaseAddress = new Uri(BaseUrl) }, NullLogger<BuildEngineClient>.Instance);

    [Test]
    public async Task BuildAsync_SendsCamelCaseRequestAndParsesTheResult()
    {
        string? body = null;
        _handler.Respond(BaseUrl + "v1/builds", request =>
        {
            body = request.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {"status":"ok","issues":[],"warnings":[{"code":"floating_removed","message":"m","details":{"count":4}}],
                     "build":{"parts":[{"partNum":"3001","name":"Brick 2 x 4","colorId":4,"colorName":"Red","colorRgb":"C91A09","quantity":2}],
                       "placements":[{"partNum":"3001","colorId":4,"colorRgb":"C91A09","x":0,"y":1,"z":0,"sizeX":4,"sizeZ":2,"height":3,"rotated":false,"layer":0,"step":1,"shape":"box","facing":null},
                         {"partNum":"3040b","colorId":4,"colorRgb":"C91A09","x":0,"y":4,"z":0,"sizeX":1,"sizeZ":2,"height":3,"rotated":false,"layer":1,"step":1,"shape":"slope","facing":"-z"}],
                       "steps":[{"number":1,"kind":"layer","layer":0,"parts":[]}],
                       "stats":{"partCount":2,"uniquePartCount":1,"layerCount":2,"width":4,"depth":2,"heightPlates":7},
                       "ldraw":"0 Faro\n"},
                     "catalogSource":"Rebrickable"}
                    """,
                    System.Text.Encoding.UTF8,
                    "application/json")
            };
        });

        var result = await Client().BuildAsync(Request, CancellationToken.None);

        using var json = JsonDocument.Parse(body!);
        var root = json.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("mode").GetString(), Is.EqualTo("strict"));
            Assert.That(root.GetProperty("scene").GetProperty("shapes")[0].GetProperty("type").GetString(), Is.EqualTo("box"));
            Assert.That(root.GetProperty("scene").GetProperty("base").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("inventory")[0].GetProperty("partNum").GetString(), Is.EqualTo("3001"));
            Assert.That(result.Value.IsValid, Is.True);
            Assert.That(result.Value.Build!.Stats.HeightPlates, Is.EqualTo(7));
            Assert.That(result.Value.Build.Placements[0].SizeX, Is.EqualTo(4));
            Assert.That(result.Value.Build.Placements[1].Shape, Is.EqualTo("slope"));
            Assert.That(result.Value.Build.Placements[1].Facing, Is.EqualTo("-z"));
            Assert.That(result.Value.Warnings[0].Details!["count"].GetInt32(), Is.EqualTo(4));
        });
    }

    [Test]
    public async Task BuildAsync_InvalidSceneIsNotAnError()
    {
        _handler.RespondJson(BaseUrl + "v1/builds",
            """{"status":"invalid","issues":[{"code":"floating_region","message":"m","details":{}}],"warnings":[],"build":null}""");

        var result = await Client().BuildAsync(Request, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.IsValid, Is.False);
            Assert.That(result.Value.Issues.Single().Code, Is.EqualTo("floating_region"));
        });
    }

    [Test]
    public async Task BuildAsync_ServerErrorOrNetworkFailure_IsUnavailable()
    {
        _handler.RespondStatus(BaseUrl + "v1/builds", HttpStatusCode.InternalServerError);
        var serverError = await Client().BuildAsync(Request, CancellationToken.None);

        using var failing = new StubHttpMessageHandler().Throw(BaseUrl, new HttpRequestException("down"));
        var client = new BuildEngineClient(new HttpClient(failing) { BaseAddress = new Uri(BaseUrl) }, NullLogger<BuildEngineClient>.Instance);
        var networkError = await client.BuildAsync(Request, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(serverError.Error, Is.EqualTo(BuildEngineErrors.Unavailable));
            Assert.That(networkError.Error, Is.EqualTo(BuildEngineErrors.Unavailable));
        });
    }

    [Test]
    public void BuildAsync_Cancellation_IsNotSwallowed()
    {
        _handler.Throw(BaseUrl, new TaskCanceledException());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.That(async () => await Client().BuildAsync(Request, cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task RenderAsync_PostsPlacementsAndReturnsSvg()
    {
        string? body = null;
        _handler.Respond(BaseUrl + "v1/render", request =>
        {
            body = request.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(FakeBuildEngine.Svg) };
        });

        var result = await Client().RenderAsync(
            new EngineRenderRequest("Faro",
                [new BuildPlacement("3001", "C91A09", 0, 1, 0, 4, 2, 3, 2), new BuildPlacement("3045", "C91A09", 0, 4, 0, 2, 2, 3, 2, "corner", "+x-z")],
                2),
            CancellationToken.None);

        using var json = JsonDocument.Parse(body!);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(FakeBuildEngine.Svg));
            Assert.That(json.RootElement.GetProperty("step").GetInt32(), Is.EqualTo(2));
            Assert.That(json.RootElement.GetProperty("placements")[0].GetProperty("sizeX").GetInt32(), Is.EqualTo(4));
            Assert.That(json.RootElement.GetProperty("placements")[0].GetProperty("colorRgb").GetString(), Is.EqualTo("C91A09"));
            Assert.That(json.RootElement.GetProperty("placements")[0].GetProperty("shape").GetString(), Is.EqualTo("box"));
            Assert.That(json.RootElement.GetProperty("placements")[1].GetProperty("shape").GetString(), Is.EqualTo("corner"));
            Assert.That(json.RootElement.GetProperty("placements")[1].GetProperty("facing").GetString(), Is.EqualTo("+x-z"));
        });
    }

    [Test]
    public async Task RenderAsync_Failure_IsUnavailable()
    {
        _handler.RespondStatus(BaseUrl + "v1/render", HttpStatusCode.UnprocessableEntity);

        var result = await Client().RenderAsync(new EngineRenderRequest("Faro", [], null), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(BuildEngineErrors.Unavailable));
    }

    [Test]
    public async Task PreviewAsync_PostsTheSceneAndReturnsSvg()
    {
        string? body = null;
        _handler.Respond(BaseUrl + "v1/preview", request =>
        {
            body = request.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(FakeBuildEngine.Svg) };
        });

        var result = await Client().PreviewAsync(Request, CancellationToken.None);

        using var json = JsonDocument.Parse(body!);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(FakeBuildEngine.Svg));
            Assert.That(json.RootElement.GetProperty("title").GetString(), Is.EqualTo("Faro"));
            Assert.That(json.RootElement.GetProperty("scene").GetProperty("shapes")[0].GetProperty("type").GetString(), Is.EqualTo("box"));
            Assert.That(json.RootElement.GetProperty("inventory")[0].GetProperty("partNum").GetString(), Is.EqualTo("3001"));
        });
    }

    [Test]
    public async Task PreviewAsync_NothingBuildable_IsNotAnOutage()
    {
        _handler.RespondStatus(BaseUrl + "v1/preview", HttpStatusCode.UnprocessableEntity);

        var result = await Client().PreviewAsync(Request, CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(BuildEngineErrors.NothingToPreview));
    }

    [Test]
    public async Task PreviewAsync_ServerError_IsUnavailable()
    {
        _handler.RespondStatus(BaseUrl + "v1/preview", HttpStatusCode.InternalServerError);

        var result = await Client().PreviewAsync(Request, CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(BuildEngineErrors.Unavailable));
    }

    [Test]
    public async Task BuildAsync_SendsComponentsInTheEngineFormat()
    {
        string? body = null;
        _handler.Respond(BaseUrl + "v1/builds", request =>
        {
            body = request.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(FakeBuildEngine.Valid) };
        });
        var scene = new BuildScene([], Components:
        [
            new SceneComponent("cylinder", "corpo", "Black", Radius: 4, Height: 8, Hollow: true, OpenTop: false),
            new SceneComponent("handle", "manico", "Reddish Brown", Attach: new ComponentAttach("corpo", "right"), On: "corpo")
        ]);

        await Client().BuildAsync(new EngineBuildRequest("Tazza", scene, null), CancellationToken.None);

        using var json = JsonDocument.Parse(body!);
        var components = json.RootElement.GetProperty("scene").GetProperty("components");
        Assert.Multiple(() =>
        {
            Assert.That(components[0].GetProperty("openTop").GetBoolean(), Is.False);
            Assert.That(components[0].GetProperty("wall").GetInt32(), Is.EqualTo(1));
            Assert.That(components[0].GetProperty("pattern").GetString(), Is.EqualTo("fill"));
            Assert.That(components[1].GetProperty("attach").GetProperty("side").GetString(), Is.EqualTo("right"));
            Assert.That(components[1].GetProperty("on").GetString(), Is.EqualTo("corpo"));
        });
    }
}
