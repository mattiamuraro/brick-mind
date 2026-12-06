using BrickMind.ApiService.Features.Recognition;
using BrickMind.ApiService.Infrastructure.Catalog;
using BrickMind.ApiService.Infrastructure.Recognition;
using BrickMind.ApiService.Shared;
using BrickMind.ApiService.Tests.TestDoubles;
using BrickMind.Data;
using BrickMind.Data.Sets;
using BrickMind.Data.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Tests.Features.Recognition;

public class RecognizeSetTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0];

    private SqliteDatabase _database = null!;
    private AppDbContext _dbContext = null!;
    private StubSource _source = null!;
    private Guid _userId;

    [SetUp]
    public async Task SetUp()
    {
        _database = new SqliteDatabase();
        _dbContext = _database.CreateContext();
        _source = new StubSource();

        var user = User.Create("mario@example.com", "Mario", DateTime.UtcNow);
        _dbContext.Users.Add(user);
        await _dbContext.SaveChangesAsync();
        _userId = user.Id;
    }

    [TearDown]
    public void TearDown()
    {
        _dbContext.Dispose();
        _database.Dispose();
    }

    private RecognizeSet.Handler CreateHandler(ISetRecognizer recognizer, int maxCandidates = 3)
    {
        var store = new CatalogSetStore(
            _dbContext,
            _source,
            Options.Create(new CatalogOptions()),
            TimeProvider.System,
            NullLogger<CatalogSetStore>.Instance);
        return new RecognizeSet.Handler(
            recognizer,
            store,
            _source,
            _dbContext,
            Options.Create(new RecognitionOptions { MaxCandidates = maxCandidates }),
            NullLogger<RecognizeSet.Handler>.Instance);
    }

    [Test]
    public async Task CandidatesAreVerifiedOnCatalogDeduplicatedAndOrdered()
    {
        var handler = CreateHandler(new SampleSetRecognizer());

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Candidates.Select(c => c.SetNumber), Is.EqualTo(new[] { "10001-1", "10003-1" }));
            Assert.That(result.Value.Candidates[0].Name, Is.EqualTo("Sample Space Shuttle"));
            Assert.That(result.Value.Candidates[0].NumParts, Is.EqualTo(1250));
            Assert.That(result.Value.Candidates[0].Confidence, Is.EqualTo(0.92));
            Assert.That(result.Value.Candidates[0].MatchedBy, Is.EqualTo(RecognizeSet.MatchSources.Number));
            Assert.That(result.Value.Candidates.Any(c => c.IsInCollection), Is.False);
            Assert.That(result.Value.Unmatched, Is.EqualTo(new[] { "99999-1" }));
            Assert.That(result.Value.Description, Is.Not.Empty);
        });
    }

    [Test]
    public async Task DoesNotAddAnythingToTheCollection()
    {
        var handler = CreateHandler(new SampleSetRecognizer());

        await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(_dbContext.UserSets.Count(), Is.Zero);
    }

    [Test]
    public async Task MarksSetsAlreadyInCollection()
    {
        _dbContext.CatalogSets.Add(CatalogSet.Create("10003-1"));
        _dbContext.UserSets.Add(UserSet.Create(_userId, "10003-1", 1, null, DateTime.UtcNow));
        await _dbContext.SaveChangesAsync();
        var handler = CreateHandler(new SampleSetRecognizer());

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(
            result.Value.Candidates.ToDictionary(c => c.SetNumber, c => c.IsInCollection),
            Is.EqualTo(new Dictionary<string, bool> { ["10001-1"] = false, ["10003-1"] = true }));
    }

    [Test]
    public async Task StopsAfterMaxCandidates()
    {
        var handler = CreateHandler(new SampleSetRecognizer(), maxCandidates: 1);

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(result.Value.Candidates.Select(c => c.SetNumber), Is.EqualTo(new[] { "10001-1" }));
    }

    [Test]
    public async Task NumberWithDifferentName_FallsBackToNameSearch()
    {
        // Caso tipico dei modelli montati: nome giusto, numero "ricordato" male (esiste ma è un altro set).
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("10002", "Race Car", 0.9)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates.Select(c => c.SetNumber), Is.EqualTo(new[] { "10003-1", "10002-1" }));
            Assert.That(result.Value.Candidates[0].MatchedBy, Is.EqualTo(RecognizeSet.MatchSources.Name));
            Assert.That(result.Value.Candidates[0].Confidence, Is.EqualTo(0.9 * RecognizeSet.Handler.NameSearchPenalty).Within(1e-9));
            Assert.That(result.Value.Candidates[1].Confidence, Is.EqualTo(0.9 * RecognizeSet.Handler.NameMismatchPenalty).Within(1e-9));
            Assert.That(_source.Searched, Is.EqualTo(new[] { "Race Car" }));
        });
    }

    [Test]
    public async Task UnknownNumber_FallsBackToNameSearch()
    {
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("88888", "Lighthouse", 0.5)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates.Single().SetNumber, Is.EqualTo("10004-1"));
            Assert.That(result.Value.Candidates.Single().IsAvailable, Is.Null);
            Assert.That(result.Value.Unmatched, Is.EqualTo(new[] { "88888-1" }));
        });
    }

    [Test]
    public async Task MatchingNumberAndName_DoesNotSearchByName()
    {
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("10001", "LEGO space shuttle", 0.8)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates.Single().Confidence, Is.EqualTo(0.8));
            Assert.That(_source.Searched, Is.Empty);
        });
    }

    [Test]
    public async Task OnlyNameGuess_SearchFailing_ReturnsCatalogUnavailable()
    {
        _source.Fail = true;
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("not a number!", "Lighthouse", 0.5)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo("Sets.CatalogUnavailable"));
    }

    [Test]
    public async Task NameSearchResults_HaveDecreasingConfidence()
    {
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("", "Sample", 1.0)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        var penalty = RecognizeSet.Handler.NameSearchPenalty;
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates.Select(c => c.SetNumber), Is.EqualTo(new[] { "10002-1", "10001-1", "10004-1" }));
            Assert.That(result.Value.Candidates.Select(c => c.Confidence),
                Is.EqualTo(new[] { penalty, penalty * penalty, penalty * penalty * penalty }).Within(1e-9));
            Assert.That(result.Value.Candidates.All(c => c.MatchedBy == RecognizeSet.MatchSources.Name), Is.True);
        });
    }

    [Test]
    public async Task SameSetByNumberAndByName_KeepsHighestConfidence()
    {
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("10001", "Shuttle", 0.5), new RecognizedSet("", "Space Shuttle", 0.9)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        var candidate = result.Value.Candidates.Single();
        Assert.Multiple(() =>
        {
            Assert.That(candidate.SetNumber, Is.EqualTo("10001-1"));
            Assert.That(candidate.Confidence, Is.EqualTo(0.9 * RecognizeSet.Handler.NameSearchPenalty).Within(1e-9));
            Assert.That(candidate.MatchedBy, Is.EqualTo(RecognizeSet.MatchSources.Name));
        });
    }

    [Test]
    public async Task OnlyTheFirstGuessesAreVerified()
    {
        var guesses = Enumerable.Range(0, RecognizeSet.Handler.MaxGuesses + 3)
            .Select(i => new RecognizedSet($"{20000 + i}", null, 0.5))
            .ToList();
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(guesses, null)));

        await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(_source.Requested, Has.Count.EqualTo(RecognizeSet.Handler.MaxGuesses));
    }

    [Test]
    public async Task NumberAndNameBothUnknown_ReturnsUnmatchedOnce()
    {
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("88888", "Nonexistent", 0.5), new RecognizedSet("88888-1", null, 0.4)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates, Is.Empty);
            Assert.That(result.Value.Unmatched, Is.EqualTo(new[] { "88888-1" }));
        });
    }

    [Test]
    public async Task CatalogDownButSomeCandidatesFound_ReturnsWhatWasFound()
    {
        _source.FailSearch = true;
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition(
            [new RecognizedSet("10001", null, 0.9), new RecognizedSet("", "Lighthouse", 0.5)], null)));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(result.Value.Candidates.Select(c => c.SetNumber), Is.EqualTo(new[] { "10001-1" }));
    }

    [TestCase("image/png")]
    [TestCase("image/webp")]
    [TestCase("IMAGE/JPEG")]
    public async Task SupportedMediaTypes_AreAccepted(string mediaType)
    {
        var handler = CreateHandler(new SampleSetRecognizer());

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, mediaType), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [TestCase("Millennium Falcon", "Millennium Falcon", true)]
    [TestCase("Ghostbusters Ecto-1", "Ghostbusters ECTO-1", true)]
    [TestCase("Titanic", "LEGO Titanic", true)]
    [TestCase("Titanic", "Big Ben", false)]
    [TestCase("LEGO set", "LEGO Set", false)]
    public void SetNames_AreSimilar(string a, string b, bool expected)
    {
        Assert.That(RecognizeSet.SetNames.AreSimilar(a, b), Is.EqualTo(expected));
    }

    [Test]
    public async Task CatalogUnavailableAndNoCandidates_ReturnsCatalogUnavailable()
    {
        _source.Fail = true;
        var handler = CreateHandler(new SampleSetRecognizer());

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(result.Error.Code, Is.EqualTo("Sets.CatalogUnavailable"));
    }

    [Test]
    public async Task NothingRecognized_ReturnsEmptyResult()
    {
        var handler = CreateHandler(new FixedRecognizer(new SetRecognition([], "Un gatto.")));

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/png"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Candidates, Is.Empty);
            Assert.That(result.Value.Unmatched, Is.Empty);
            Assert.That(result.Value.Description, Is.EqualTo("Un gatto."));
        });
    }

    [Test]
    public async Task RecognizerFailure_IsReturned()
    {
        var handler = CreateHandler(new DisabledSetRecognizer());

        var result = await handler.HandleAsync(_userId, new RecognizeSet.Command(Jpeg, "image/jpeg"), CancellationToken.None);

        Assert.That(result.Error, Is.EqualTo(RecognitionErrors.Disabled));
    }

    [TestCase(0, "image/jpeg")]
    [TestCase(4, "image/gif")]
    [TestCase(4, "")]
    public async Task InvalidImage_ReturnsValidationErrorWithoutCallingRecognizer(int length, string mediaType)
    {
        var recognizer = new FixedRecognizer(new SetRecognition([], null));
        var handler = CreateHandler(recognizer);

        var result = await handler.HandleAsync(
            _userId, new RecognizeSet.Command(new byte[length], mediaType), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
            Assert.That(result.Error.ValidationErrors.Keys, Does.Contain("image"));
            Assert.That(recognizer.Calls, Is.Zero);
        });
    }

    [Test]
    public async Task TooLargeImage_ReturnsValidationError()
    {
        var handler = CreateHandler(new SampleSetRecognizer());

        var result = await handler.HandleAsync(
            _userId, new RecognizeSet.Command(new byte[RecognizeSet.MaxImageBytes + 1], "image/jpeg"), CancellationToken.None);

        Assert.That(result.Error.ValidationErrors.Keys, Does.Contain("image"));
    }

    private sealed class FixedRecognizer(SetRecognition recognition) : ISetRecognizer
    {
        public int Calls { get; private set; }

        public Task<Result<SetRecognition>> RecognizeAsync(
            ReadOnlyMemory<byte> image,
            string mediaType,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<Result<SetRecognition>>(recognition);
        }
    }

    private sealed class StubSource : ISetCatalogSource, ISetCatalogSearch
    {
        private readonly SampleSetCatalogSource _sample = new();

        public bool Fail { get; set; }

        public bool FailSearch { get; set; }

        public List<string> Requested { get; } = [];

        public List<string> Searched { get; } = [];

        public Task<IReadOnlyList<CatalogSearchResult>> SearchAsync(string text, int limit, CancellationToken cancellationToken)
        {
            Searched.Add(text);
            return Fail || FailSearch
                ? throw new HttpRequestException("down")
                : _sample.SearchAsync(text, limit, cancellationToken);
        }

        public Task<ExternalSetData?> FindAsync(string setNumber, CancellationToken cancellationToken)
        {
            Requested.Add(setNumber);
            return Fail ? throw new HttpRequestException("down") : _sample.FindAsync(setNumber, cancellationToken);
        }
    }
}
