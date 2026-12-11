using System.IO.Compression;
using System.Net;
using System.Text;
using BrickMind.ApiService.Features.Dashboard;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Infrastructure.Parts;

public class PartExternalSourcesTests
{
    private const string Downloads = "https://cdn.example/downloads/";
    private const string RebrickableApi = "https://rebrickable.com/api/v3/";
    private const string BrickLinkApi = "https://api.bricklink.com/api/store/v1/";

    [TestCase("2.32", 2.32)]
    [TestCase("1/3", 0.333)]
    [TestCase("4", 4)]
    public void ParseBrickLinkNumber_ValidValues(string value, decimal expected) =>
        Assert.That(PartPhysicalData.ParseBrickLinkNumber(value), Is.EqualTo(expected));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("0")]
    [TestCase("?")]
    [TestCase("1/0")]
    public void ParseBrickLinkNumber_MissingOrInvalid_IsNull(string? value) =>
        Assert.That(PartPhysicalData.ParseBrickLinkNumber(value), Is.Null);

    [TestCase("Brick 2 x 4", 2, 4, 1)]
    [TestCase("Brick 4 x 2", 2, 4, 1)]
    [TestCase("Brick 1 x 2 x 3", 1, 2, 3)]
    [TestCase("Plate 1 x 6", 1, 6, 1.0 / 3)]
    public void SizeOf_RecognizedShapes_ShortSideFirst(string name, double width, double length, double height) =>
        Assert.That(PartEstimates.SizeOf(name), Is.EqualTo(new PartEstimates.Size(width, length, height)));

    [Test]
    public void SizeOf_UnrecognizedShape_IsNull() =>
        Assert.That(PartEstimates.SizeOf("Minifig Head"), Is.Null);

    [Test]
    public async Task BrickLinkPhysicalData_UsesTheBrickLinkNumberFromRebrickable()
    {
        var handler = new StubHttpMessageHandler()
            .RespondJson($"{RebrickableApi}lego/parts/3001/", """{"part_num":"3001","name":"Brick 2 x 4","external_ids":{"BrickLink":["3001b"],"LEGO":["3001"]}}""")
            .RespondJson($"{BrickLinkApi}items/PART/3001b", """{"meta":{"code":200},"data":{"no":"3001b","name":"Brick 2 x 4","weight":"2.32","dim_x":"4","dim_y":"2","dim_z":"1","is_obsolete":false}}""");
        var source = new BrickLinkPartPhysicalDataSource(
            CatalogClients.BrickLink(handler), CatalogClients.Rebrickable(handler), CatalogClients.Options());

        var data = await source.FindAsync("3001", CancellationToken.None);

        Assert.That(data, Is.EqualTo(new ExternalPartPhysicalData("3001b", 2.32m, 4, 2, 1)));
    }

    [Test]
    public async Task BrickLinkPhysicalData_WithoutRebrickableKey_UsesTheSameNumber()
    {
        var handler = new StubHttpMessageHandler()
            .RespondJson($"{BrickLinkApi}items/PART/3001", """{"meta":{"code":404,"message":"not found"}}""");
        var options = CatalogClients.Options(rebrickableKey: null);
        var source = new BrickLinkPartPhysicalDataSource(
            CatalogClients.BrickLink(handler, options), CatalogClients.Rebrickable(handler, options), options);

        Assert.Multiple(async () =>
        {
            Assert.That(await source.FindAsync("3001", CancellationToken.None), Is.Null);
            Assert.That(handler.RequestsTo(RebrickableApi), Is.Empty);
        });
    }

    [Test]
    public async Task RebrickableColors_MapsColorsWithABrickLinkId()
    {
        var handler = new StubHttpMessageHandler().RespondJson(
            $"{RebrickableApi}lego/colors/",
            """{"count":3,"next":null,"results":[{"id":4,"name":"Red","external_ids":{"BrickLink":{"ext_ids":[5],"ext_descrs":[["Red"]]}}},{"id":-1,"name":"[Unknown]","external_ids":{"Peeron":{"ext_ids":[null],"ext_descrs":[["?"]]}}},{"id":0,"name":"Black","external_ids":{"BrickLink":{"ext_ids":[null,11],"ext_descrs":[["Black"]]}}},{"id":15,"name":"White","external_ids":{"BrickLink":{"ext_ids":[1,999],"ext_descrs":[["White"]]}}}]}""");

        var ids = await CatalogClients.Rebrickable(handler).GetBrickLinkColorIdsAsync(CancellationToken.None);

        Assert.That(ids, Is.EquivalentTo(new Dictionary<int, int> { [4] = 5, [15] = 1, [0] = 11 }));
    }

    private static HttpResponseMessage Gzip(string csv)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(csv));
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(buffer.ToArray()) };
    }

    private static RebrickablePartsCatalogSource Source(StubHttpMessageHandler handler, string? rebrickableKey = null)
    {
        var options = CatalogClients.Options(rebrickableKey: rebrickableKey);
        return new RebrickablePartsCatalogSource(
            new HttpClient(handler) { BaseAddress = new Uri(Downloads) },
            CatalogClients.Rebrickable(handler, options),
            options,
            NullLogger<RebrickablePartsCatalogSource>.Instance);
    }

    [Test]
    public async Task RebrickableSource_Signature_CombinesTheETagsOfEveryFile()
    {
        var handler = new StubHttpMessageHandler().Respond(Downloads, request =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue($"\"{request.RequestUri!.Segments[^1]}\"");
            return response;
        });

        var signature = await Source(handler).GetSignatureAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(handler.Requests.Select(r => r.Method), Is.All.EqualTo(HttpMethod.Head));
            Assert.That(signature, Does.StartWith("sets=\"sets.csv.gz\";inventories=\"inventories.csv.gz\";"));
            Assert.That(handler.Requests, Has.Count.EqualTo(RebrickableCatalogBuilder.Files.Count));
        });
    }

    [Test]
    public async Task RebrickableSource_NoVersionHeader_HasNoSignature()
    {
        var handler = new StubHttpMessageHandler().RespondStatus(Downloads, HttpStatusCode.OK);

        Assert.That(await Source(handler).GetSignatureAsync(CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task RebrickableSource_Load_ReadsTheCompressedFiles()
    {
        var files = new Dictionary<string, string>
        {
            ["sets"] = "set_num,name,year\n1-1,A,2020\n",
            ["inventories"] = "id,version,set_num\n1,1,1-1\n",
            ["inventory_minifigs"] = "inventory_id,fig_num,quantity\n",
            ["inventory_parts"] = "inventory_id,part_num,color_id,quantity,is_spare,img_url\n1,3001,4,1,False,\n",
            ["elements"] = "element_id,part_num,color_id,design_id\n",
            ["parts"] = "part_num,name,part_cat_id,part_material\n3001,Brick 2 x 4,11,Plastic\n",
            ["part_categories"] = "id,name\n11,Bricks\n",
            ["colors"] = "id,name,rgb,is_trans\n4,Red,C91A09,False\n"
        };
        var handler = new StubHttpMessageHandler()
            .Respond(Downloads, request => Gzip(files[request.RequestUri!.Segments[^1].Replace(".csv.gz", "")]));

        var snapshot = await Source(handler).LoadAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(snapshot.Parts.Single().YearTo, Is.EqualTo(2020));
            Assert.That(snapshot.Colors.Single().BrickLinkId, Is.Null, "senza chiave Rebrickable nessuna corrispondenza BrickLink");
        });
    }

    [Test]
    public void RebrickableSource_FileMissing_Throws()
    {
        var handler = new StubHttpMessageHandler().RespondStatus(Downloads, HttpStatusCode.NotFound);

        Assert.That(async () => await Source(handler).LoadAsync(CancellationToken.None), Throws.TypeOf<HttpRequestException>());
    }
}
