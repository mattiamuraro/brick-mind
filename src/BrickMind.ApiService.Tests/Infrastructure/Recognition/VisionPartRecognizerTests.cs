using BrickMind.ApiService.Infrastructure.Recognition;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace BrickMind.ApiService.Tests.Infrastructure.Recognition;

public class VisionPartRecognizerTests
{
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0];

    [Test]
    public async Task SendsImageAndMapsCandidatesColorAndDescription()
    {
        var chat = new FakeChatClient(
            """
            {"candidates":[
              {"name":" Plate 2 x 4 ","partNumber":null,"confidence":0.3},
              {"name":"Brick 2 x 4","partNumber":" 3001 ","confidence":"0.8"},
              {"name":"","partNumber":"","confidence":1},
              {"name":"Tile 1 x 1","partNumber":"null","confidence":5}
            ],"color":" Light Bluish Gray ","description":"Un mattoncino."}
            """);
        var recognizer = new VisionPartRecognizer(chat, NullLogger<VisionPartRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/png", CancellationToken.None);

        var image = chat.Messages.SelectMany(m => m.Contents).OfType<DataContent>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Candidates.Select(c => c.Name), Is.EqualTo(new[] { "Tile 1 x 1", "Brick 2 x 4", "Plate 2 x 4" }));
            Assert.That(result.Value.Candidates[0].Confidence, Is.EqualTo(1), "confidenza limitata a [0, 1]");
            Assert.That(result.Value.Candidates[1].PartNumber, Is.EqualTo("3001"));
            Assert.That(result.Value.Candidates[2].PartNumber, Is.Null);
            Assert.That(result.Value.ColorName, Is.EqualTo("Light Bluish Gray"));
            Assert.That(result.Value.Description, Is.EqualTo("Un mattoncino."));
            Assert.That(image.MediaType, Is.EqualTo("image/png"));
            Assert.That(chat.Messages[0].Role, Is.EqualTo(ChatRole.System));
            Assert.That(chat.Options!.ResponseFormat, Is.InstanceOf<ChatResponseFormatJson>());
        });
    }

    private static async Task<IReadOnlyList<RecognizedPart>> CandidatesFor(string response)
    {
        var recognizer = new VisionPartRecognizer(new FakeChatClient(response), NullLogger<VisionPartRecognizer>.Instance);
        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);
        return result.Value.Candidates;
    }

    [Test]
    public async Task ThinSideWall_MakesAPlateEvenIfTheModelSaysBrick()
    {
        var candidates = await CandidatesFor(
            """
            {"top":"studs","studRows":2,"studsPerRow":1,"sideHeight":0.8,"type":"Brick",
             "candidates":[{"name":"Brick 1 x 2","partNumber":null,"confidence":0.9}],"color":"White"}
            """);

        Assert.Multiple(() =>
        {
            Assert.That(candidates.Select(c => c.Name), Is.EqualTo(new[] { "Plate 1 x 2", "Brick 1 x 2", "Tile 1 x 2" }));
            Assert.That(candidates.Select(c => c.Confidence), Is.EqualTo(new[] { 0.9, 0.9 * 0.6, 0.9 * 0.4 }).Within(0.001));
        });
    }

    [Test]
    public async Task TallSideWall_KeepsTheBrick_AndAddsDifferentFreeNamesAfterwards()
    {
        var candidates = await CandidatesFor(
            """
            {"top":"studs","studRows":1,"studsPerRow":2,"sideHeight":1.2,"type":"Brick","partNumber":"3004",
             "candidates":[{"name":"Brick 2 x 4","partNumber":null,"confidence":0.8}]}
            """);

        Assert.Multiple(() =>
        {
            Assert.That(candidates[0].Name, Is.EqualTo("Brick 1 x 2"));
            Assert.That(candidates[0].PartNumber, Is.EqualTo("3004"));
            Assert.That(candidates.Select(c => c.Name), Does.Contain("Brick 2 x 4"));
            Assert.That(candidates.Single(c => c.Name == "Brick 2 x 4").Confidence, Is.EqualTo(0.8 * 0.7).Within(0.001));
        });
    }

    [Test]
    public async Task SmoothTop_IsATile()
    {
        var candidates = await CandidatesFor(
            """{"top":"smooth","studRows":2,"studsPerRow":2,"sideHeight":0.4,"type":"Plate","candidates":[]}""");

        Assert.That(candidates.Select(c => c.Name), Is.EqualTo(new[] { "Tile 2 x 2", "Plate 2 x 2", "Brick 2 x 2" }));
    }

    [TestCase("""{"top":"studs","studRows":2,"studsPerRow":2,"sideHeight":1.2,"type":"Slope","candidates":[{"name":"Slope 45 2 x 2","confidence":0.7}]}""")]
    [TestCase("""{"top":"studs","studRows":0,"studsPerRow":2,"type":"Brick","candidates":[{"name":"Slope 45 2 x 2","confidence":0.7}]}""")]
    public async Task OtherTypesOrMissingCounts_UseTheModelNames(string response)
    {
        var candidates = await CandidatesFor(response);

        Assert.That(candidates.Select(c => c.Name), Is.EqualTo(new[] { "Slope 45 2 x 2" }));
    }

    [Test]
    public void Prompt_HasNoConcreteJsonExampleToCopy() =>
        // Con un esempio come {"name":"Brick 2 x 4"} il modello tendeva a rispondere 2 x 4 anche per pezzi diversi.
        Assert.That(VisionPartRecognizer.SystemPrompt, Does.Not.Contain("{\"").And.Not.Contain("2 x 4"));

    [Test]
    public async Task UnparseableResponse_ReturnsInvalidResponse()
    {
        var recognizer = new VisionPartRecognizer(new FakeChatClient("non lo so"), NullLogger<VisionPartRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(RecognitionErrors.InvalidResponse));
    }

    [Test]
    public async Task ModelUnreachable_ReturnsUnavailable()
    {
        var recognizer = new VisionPartRecognizer(
            new FakeChatClient(new HttpRequestException("connection refused")), NullLogger<VisionPartRecognizer>.Instance);

        var result = await recognizer.RecognizeAsync(Image, "image/jpeg", CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(RecognitionErrors.Unavailable));
    }
}
