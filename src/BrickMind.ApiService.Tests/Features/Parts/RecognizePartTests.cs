using BrickMind.ApiService.Features.Parts;
using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.ApiService.Shared;
using BrickMind.Data.Parts;

namespace BrickMind.ApiService.Tests.Features.Parts;

public class RecognizePartTests : PartsTestContext
{
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0];

    private sealed class FixedRecognizer(Result<PartRecognition> result) : IPartRecognizer
    {
        public int Calls { get; private set; }

        public Task<Result<PartRecognition>> RecognizeAsync(
            ReadOnlyMemory<byte> image, string mediaType, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private async Task<Result<RecognizePart.Response>> RecognizeAsync(
        IPartRecognizer recognizer, byte[]? image = null, string mediaType = "image/jpeg")
    {
        await using var context = Database.CreateContext();
        var handler = new RecognizePart.Handler(recognizer, context, Options, Clock);
        return await handler.HandleAsync(UserId, new RecognizePart.Command(image ?? Image, mediaType), CancellationToken.None);
    }

    private async Task AddPartAsync(string partNumber, string name, int setCount)
    {
        await using var context = Database.CreateContext();
        var part = CatalogPart.Create(partNumber);
        part.UpdateFromCatalog(name, null, null, 2000, 2026, setCount, null, []);
        context.CatalogParts.Add(part);
        await context.SaveChangesAsync();
    }

    private Task<Result<RecognizePart.Response>> RecognizeAsync(string? color, params RecognizedPart[] parts) =>
        RecognizeAsync(new FixedRecognizer(new PartRecognition(parts, color, "Un pezzo.")));

    [Test]
    public async Task SampleRecognition_MatchesByNumberAndName_AndAppliesTheColor()
    {
        var result = await RecognizeAsync(new SamplePartRecognizer());

        var response = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(response.Candidates.Select(c => c.PartNumber), Is.EqualTo(new[] { "3001", "3020" }));
            Assert.That(response.Candidates[0].MatchedBy, Is.EqualTo(RecognizePart.MatchSources.Number));
            Assert.That(response.Candidates[0].Confidence, Is.EqualTo(0.9));
            Assert.That(response.Candidates[0].ColorId, Is.EqualTo(4));
            Assert.That(response.Candidates[0].ColorName, Is.EqualTo("Red"));
            Assert.That(response.Candidates[0].Status, Is.EqualTo(PartStatuses.InProduction));
            // "Plate 2x4" trovato per nome, ma non esiste in rosso: confidenza ridotta e nessun colore.
            Assert.That(response.Candidates[1].MatchedBy, Is.EqualTo(RecognizePart.MatchSources.Name));
            Assert.That(response.Candidates[1].Confidence, Is.EqualTo(0.5 * RecognizePart.ColorMismatchPenalty).Within(0.001));
            Assert.That(response.Candidates[1].ColorId, Is.Null);
            Assert.That(response.SearchText, Is.EqualTo("Brick 2 x 4"));
            Assert.That(response.ColorName, Is.EqualTo("Red"));
            Assert.That(response.Description, Is.Not.Empty);
        });
    }

    [Test]
    public async Task GenericName_ReturnsTheMostUsedPartsFirst()
    {
        var result = await RecognizeAsync(null, new RecognizedPart("Brick", null, 0.6));

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates.Select(c => c.PartNumber), Is.EqualTo(new[] { "3001", "3062a" }));
            Assert.That(result.Value.Candidates[1].Confidence, Is.EqualTo(0.6 * RecognizePart.NextResultPenalty).Within(0.001));
        });
    }

    [Test]
    public async Task WordsInAnotherOrder_AreFoundWordByWord()
    {
        var result = await RecognizeAsync(null, new RecognizedPart("Round Brick Solid", null, 1));

        var candidate = result.Value.Candidates.Single();
        Assert.Multiple(() =>
        {
            Assert.That(candidate.PartNumber, Is.EqualTo("3062a"));
            Assert.That(candidate.MatchedBy, Is.EqualTo(RecognizePart.MatchSources.Words));
            Assert.That(candidate.Confidence, Is.EqualTo(0.7).Within(0.001));
            Assert.That(candidate.Status, Is.EqualTo(PartStatuses.Retired));
        });
    }

    [Test]
    public async Task UnknownTrailingWords_AreDroppedWithLowerConfidence()
    {
        var result = await RecognizeAsync(null, new RecognizedPart("Brick Round Transparent", null, 1));

        var candidate = result.Value.Candidates.Single();
        Assert.Multiple(() =>
        {
            Assert.That(candidate.PartNumber, Is.EqualTo("3062a"));
            Assert.That(candidate.Confidence, Is.EqualTo(0.7 * 0.7).Within(0.001));
        });
    }

    [Test]
    public async Task Sizes_AreMatchedAsWholeWords()
    {
        await AddPartAsync("3005", "Brick 1 x 1", 100);
        await AddPartAsync("6111", "Brick 1 x 10", 5000);

        var result = await RecognizeAsync(null, new RecognizedPart("Brick 1x1", null, 0.9));

        Assert.That(result.Value.Candidates.Select(c => c.PartNumber), Is.EqualTo(new[] { "3005" }));
    }

    [Test]
    public async Task NameEndingWithTheText_ComesBeforeMoreUsedLongerNames()
    {
        await AddPartAsync("3700", "Technic Brick 1 x 2 with Hole", 100);
        await AddPartAsync("85943", "Technic Brick 1 x 2 with Hole and Dual Beam Extensions", 5000);

        var result = await RecognizeAsync(null, new RecognizedPart("Brick 1 x 2 with Hole", null, 1));

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates.Select(c => c.PartNumber), Is.EqualTo(new[] { "3700", "85943" }));
            Assert.That(result.Value.Candidates[0].Confidence, Is.EqualTo(0.9).Within(0.001));
        });
    }

    [Test]
    public async Task PartNumberOfAnotherType_IsNotTrusted()
    {
        var result = await RecognizeAsync(null, new RecognizedPart("Plate 1 x 2", "3001", 0.9));

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates[0].PartNumber, Is.EqualTo("3023"));
            Assert.That(result.Value.Candidates.Single(c => c.PartNumber == "3001").Confidence,
                Is.EqualTo(0.9 * RecognizePart.NumberMismatchPenalty).Within(0.001));
        });
    }

    [Test]
    public async Task UnknownPart_ReturnsNoCandidates()
    {
        var result = await RecognizeAsync(null, new RecognizedPart("Wheel Hub", "123456", 0.9));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Candidates, Is.Empty);
            Assert.That(result.Value.SearchText, Is.EqualTo("Wheel Hub"));
        });
    }

    [Test]
    public async Task ColorName_IsMatchedToleratingGrey()
    {
        var result = await RecognizeAsync("light bluish grey", new RecognizedPart("Plate 1 x 2", null, 0.8));

        var candidate = result.Value.Candidates.Single();
        Assert.Multiple(() =>
        {
            Assert.That(candidate.ColorId, Is.EqualTo(71));
            Assert.That(candidate.Confidence, Is.EqualTo(0.8));
            Assert.That(result.Value.ColorName, Is.EqualTo("Light Bluish Gray"));
        });
    }

    [Test]
    public async Task OwnedQuantity_IsReported()
    {
        await AddLooseAsync("3001", 4, 3);

        var result = await RecognizeAsync(null, new RecognizedPart("Brick 2 x 4", null, 0.8));

        Assert.That(result.Value.Candidates.Single(c => c.PartNumber == "3001").OwnedQuantity, Is.EqualTo(3));
    }

    [Test]
    public async Task InvalidImage_IsRejectedWithoutCallingTheModel()
    {
        var recognizer = new FixedRecognizer(SamplePartRecognizer.Recognition);

        var empty = await RecognizeAsync(recognizer, image: []);
        var wrongType = await RecognizeAsync(recognizer, mediaType: "application/pdf");

        Assert.Multiple(() =>
        {
            Assert.That(empty.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(wrongType.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(recognizer.Calls, Is.Zero);
        });
    }

    [Test]
    public async Task RecognitionDisabled_ReturnsTheRecognizerError()
    {
        var result = await RecognizeAsync(new DisabledPartRecognizer());

        Assert.That(result.Error, Is.EqualTo(RecognitionErrors.Disabled));
    }

    [TestCase("Brick 2x4", "Brick 2 x 4")]
    [TestCase("  Plate   1X2 ", "Plate 1 x 2")]
    [TestCase("Brick 1×2×3", "Brick 1 x 2 x 3")]
    [TestCase("Technic Axle 6", "Technic Axle 6")]
    [TestCase(null, "")]
    public void NormalizeName_UsesTheCatalogStyle(string? name, string expected) =>
        Assert.That(RecognizePart.NormalizeName(name), Is.EqualTo(expected));
}
