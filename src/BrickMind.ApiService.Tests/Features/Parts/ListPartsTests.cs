using BrickMind.ApiService.Features.Parts;
using BrickMind.ApiService.Infrastructure.Parts;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Tests.Features.Parts;

public class ListPartsTests : PartsTestContext
{
    private async Task<Result<ListParts.Response>> ListAsync(ListParts.Filter filter, Guid? userId = null)
    {
        await using var context = Database.CreateContext();
        var handler = new ListParts.Handler(
            context, new ListParts.Validator(), new SamplePartsCatalogSource(Clock), Options, Clock);
        return await handler.HandleAsync(userId ?? UserId, filter, CancellationToken.None);
    }

    private async Task<ListParts.Response> ListOkAsync(ListParts.Filter filter, Guid? userId = null)
    {
        var result = await ListAsync(filter, userId);
        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }

    [Test]
    public async Task List_NoFilter_ReturnsEveryPartMostCommonFirstWithCatalogInfo()
    {
        var response = await ListOkAsync(new ListParts.Filter());

        Assert.Multiple(() =>
        {
            Assert.That(response.Items.Select(i => i.PartNumber), Is.EqualTo(new[] { "3023", "3001", "3020", "3062a", "99999pr0001" }));
            Assert.That(response.TotalCount, Is.EqualTo(5));
            Assert.That(response.Catalog, Is.EqualTo(new ListParts.CatalogInfo("Catalogo di esempio", Start, 5, false)));
        });
    }

    [Test]
    public async Task List_Items_IncludeStatusCategoryAndColorCount()
    {
        var items = (await ListOkAsync(new ListParts.Filter())).Items.ToDictionary(i => i.PartNumber);

        Assert.Multiple(() =>
        {
            Assert.That(items["3001"].Status, Is.EqualTo(PartStatuses.InProduction));
            Assert.That(items["3062a"].Status, Is.EqualTo(PartStatuses.Retired));
            Assert.That(items["99999pr0001"].Status, Is.EqualTo(PartStatuses.Unknown));
            Assert.That(items["3001"].CategoryName, Is.EqualTo("Bricks"));
            Assert.That(items["3001"].ColorCount, Is.EqualTo(3));
        });
    }

    [TestCase(PartStatuses.InProduction, new[] { "3023", "3001", "3020" })]
    [TestCase(PartStatuses.Retired, new[] { "3062a" })]
    [TestCase(PartStatuses.Unknown, new[] { "99999pr0001" })]
    public async Task List_StatusFilter_UsesTheLastYearInASet(string status, string[] expected)
    {
        var response = await ListOkAsync(new ListParts.Filter(Status: status));

        Assert.That(response.Items.Select(i => i.PartNumber), Is.EqualTo(expected));
    }

    [Test]
    public async Task List_InProductionYears_DecidesWhenAPartIsRetired()
    {
        Settings.InProductionYears = 40;

        var response = await ListOkAsync(new ListParts.Filter(Status: PartStatuses.Retired));

        Assert.That(response.Items, Is.Empty, "con 40 anni anche il 1995 conta come in produzione");
    }

    [TestCase("302", new[] { "3023", "3020" })]
    [TestCase("Plate", new[] { "3023", "3020" })]
    [TestCase("Tile", new[] { "99999pr0001" })]
    [TestCase("Brick 1 x 1", new[] { "3062a" })]
    public async Task List_Search_MatchesCodePrefixOrNameWords(string search, string[] expected)
    {
        var response = await ListOkAsync(new ListParts.Filter(Search: search));

        Assert.That(response.Items.Select(i => i.PartNumber), Is.EqualTo(expected));
    }

    [Test]
    public async Task List_CategoryFilter_ReturnsOnlyThatCategory()
    {
        var response = await ListOkAsync(new ListParts.Filter(CategoryId: 14));

        Assert.That(response.Items.Select(i => i.PartNumber), Is.EquivalentTo(new[] { "3020", "3023" }));
    }

    [Test]
    public async Task List_OwnedQuantity_SumsSetsTimesCopiesAndLooseParts()
    {
        await AddOwnedSetAsync("1-1", 2, SetPart("3001", "Brick 2 x 4", "Red", 5), SetPart("3001", "Brick 2 x 4", "Red", 1, isSpare: true));
        await AddLooseAsync("3001", 15, 7);
        await AddLooseAsync("3062a", 7, 3);

        var items = (await ListOkAsync(new ListParts.Filter())).Items.ToDictionary(i => i.PartNumber);

        Assert.Multiple(() =>
        {
            Assert.That(items["3001"].OwnedQuantity, Is.EqualTo(2 * 6 + 7));
            Assert.That(items["3062a"].OwnedQuantity, Is.EqualTo(3));
            Assert.That(items["3020"].OwnedQuantity, Is.Zero);
        });
    }

    [Test]
    public async Task List_OwnedFilter_ReturnsOnlyPartsInSetsOrLooseOfThatUser()
    {
        await AddOwnedSetAsync("1-1", 1, SetPart("3020", "Plate 2 x 4", "Black", 2));
        await AddLooseAsync("3062a", 7, 1);
        var other = await AddUserAsync("luigi");
        await AddLooseAsync("3001", 4, 9, other);

        var response = await ListOkAsync(new ListParts.Filter(Owned: true));

        Assert.That(response.Items.Select(i => i.PartNumber), Is.EquivalentTo(new[] { "3020", "3062a" }));
    }

    [TestCase(ListParts.SortOptions.Name, "3001")]
    [TestCase(ListParts.SortOptions.NameDesc, "99999pr0001")]
    [TestCase(ListParts.SortOptions.PartNumber, "3001")]
    [TestCase(ListParts.SortOptions.Oldest, "3001")]
    public async Task List_Sort_OrdersTheResults(string sort, string first)
    {
        var response = await ListOkAsync(new ListParts.Filter(Sort: sort));

        Assert.That(response.Items[0].PartNumber, Is.EqualTo(first));
    }

    [Test]
    public async Task List_Newest_PutsPartsWithoutYearsLast()
    {
        var response = await ListOkAsync(new ListParts.Filter(Sort: ListParts.SortOptions.Newest));

        Assert.Multiple(() =>
        {
            Assert.That(response.Items[^1].PartNumber, Is.EqualTo("99999pr0001"));
            Assert.That(response.Items[^2].PartNumber, Is.EqualTo("3062a"));
        });
    }

    [Test]
    public async Task List_Pagination_ReturnsTheRequestedPage()
    {
        var response = await ListOkAsync(new ListParts.Filter(Page: 2, PageSize: 2));

        Assert.Multiple(() =>
        {
            Assert.That(response.Items.Select(i => i.PartNumber), Is.EqualTo(new[] { "3020", "3062a" }));
            Assert.That((response.Page, response.PageSize, response.TotalCount), Is.EqualTo((2, 2, 5)));
        });
    }

    [Test]
    public async Task List_InvalidFilter_ReturnsValidationErrors()
    {
        var result = await ListAsync(new ListParts.Filter(Status: "lost", Sort: "random", Page: 0, PageSize: 500));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.ValidationErrors.Keys, Is.EquivalentTo(new[] { "Status", "Sort", "Page", "PageSize" }));
        });
    }

    [Test]
    public async Task Categories_ReturnOnlyCategoriesWithPartsSortedByName()
    {
        await using var context = Database.CreateContext();
        var categories = await new ListPartCategories.Handler(context).HandleAsync(CancellationToken.None);

        Assert.That(categories, Is.EqualTo(new[]
        {
            new ListPartCategories.Item(11, "Bricks", 1),
            new ListPartCategories.Item(20, "Bricks Round and Cones", 1),
            new ListPartCategories.Item(14, "Plates", 2),
            new ListPartCategories.Item(19, "Tiles", 1)
        }));
    }
}
