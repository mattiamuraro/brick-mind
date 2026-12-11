using BrickMind.ApiService.Infrastructure.Parts;

namespace BrickMind.ApiService.Tests.Infrastructure.Parts;

public class RebrickableCatalogBuilderTests
{
    /// <summary>
    /// Due set (1990 e 2024, il secondo in due versioni d'inventario) e una minifigura contenuta nel set del 2024.
    /// </summary>
    private static readonly Dictionary<string, string> Files = new()
    {
        ["sets"] = "set_num,name,year,theme_id,num_parts,img_url\n100-1,Old Set,1990,1,10,\n200-1,New Set,2024,1,20,\n",
        ["inventories"] = "id,version,set_num\n1,1,100-1\n2,1,200-1\n3,2,200-1\n9,1,fig-000001\n",
        ["inventory_minifigs"] = "inventory_id,fig_num,quantity\n2,fig-000001,1\n",
        ["inventory_parts"] =
            "inventory_id,part_num,color_id,quantity,is_spare,img_url\n" +
            "1,3001,4,2,False,https://cdn.example/3001-red.jpg\n" +
            "2,3001,4,4,False,\n" +
            "3,3001,4,4,False,\n" +
            "2,3001,15,1,False,https://cdn.example/3001-white.jpg\n" +
            "1,3062a,7,1,False,\n" +
            "9,973pr1,1,1,False,https://cdn.example/torso.jpg\n" +
            "1,3001,999,1,False,\n",
        ["elements"] = "element_id,part_num,color_id,design_id\n300121,3001,4,3001\n4114303,3001,4,3001\n6262222,3001,71,3001\n",
        ["parts"] =
            "part_num,name,part_cat_id,part_material\n" +
            "3001,Brick 2 x 4,11,Plastic\n" +
            "3062a,\"Brick, Round 1 x 1\",20,Plastic\n" +
            "973pr1,Torso Space,60,Plastic\n" +
            "99999,Never In A Set,999,Plastic\n",
        ["part_categories"] = "id,name\n11,Bricks\n20,Bricks Round\n60,Minifig Upper Body\n",
        ["colors"] = "id,name,rgb,is_trans,num_parts,num_sets,y1,y2\n1,Blue,0055BF,False,0,0,,\n4,Red,C91A09,False,0,0,,\n7,Light Gray,9BA19D,False,0,0,,\n15,White,FFFFFF,False,0,0,,\n71,Light Bluish Gray,A0A5A9,False,0,0,,\n"
    };

    private static Task<PartsCatalogSnapshot> BuildAsync(IReadOnlyDictionary<int, int>? brickLinkColors = null) =>
        RebrickableCatalogBuilder.BuildAsync(
            (name, _) => Task.FromResult<TextReader>(new StringReader(Files[name])),
            brickLinkColors,
            CancellationToken.None);

    [Test]
    public async Task Build_PartInSeveralSets_TakesYearsAndDistinctSetsAcrossColorsAndInventoryVersions()
    {
        var snapshot = await BuildAsync();
        var brick = snapshot.Parts.Single(p => p.PartNumber == "3001");
        var red = brick.Colors.Single(c => c.ColorId == 4);
        var white = brick.Colors.Single(c => c.ColorId == 15);

        Assert.Multiple(() =>
        {
            Assert.That((brick.YearFrom, brick.YearTo, brick.SetCount), Is.EqualTo(((int?)1990, (int?)2024, 2)));
            Assert.That((red.YearFrom, red.YearTo, red.SetCount), Is.EqualTo(((int?)1990, (int?)2024, 2)));
            Assert.That((white.YearFrom, white.YearTo, white.SetCount), Is.EqualTo(((int?)2024, (int?)2024, 1)));
            Assert.That(brick.CategoryId, Is.EqualTo(11));
            Assert.That(brick.Material, Is.EqualTo("Plastic"));
        });
    }

    [Test]
    public async Task Build_ElementIds_NewestFirstAndAlsoForColorsNeverSeenInASet()
    {
        var brick = (await BuildAsync()).Parts.Single(p => p.PartNumber == "3001");

        Assert.Multiple(() =>
        {
            Assert.That(brick.Colors.Single(c => c.ColorId == 4).ElementIds, Is.EqualTo(new[] { "4114303", "300121" }));

            var gray = brick.Colors.Single(c => c.ColorId == 71);
            Assert.That(gray.ElementIds, Is.EqualTo(new[] { "6262222" }));
            Assert.That((gray.YearFrom, gray.YearTo, gray.SetCount), Is.EqualTo(((int?)null, (int?)null, 0)));
        });
    }

    [Test]
    public async Task Build_MinifigurePart_TakesTheYearsOfTheSetsContainingTheMinifigure()
    {
        var torso = (await BuildAsync()).Parts.Single(p => p.PartNumber == "973pr1");

        Assert.That((torso.YearFrom, torso.YearTo, torso.SetCount), Is.EqualTo(((int?)2024, (int?)2024, 1)));
    }

    [Test]
    public async Task Build_PartNeverInASet_IsKeptWithoutYearsAndUnknownCategoryIsDropped()
    {
        var part = (await BuildAsync()).Parts.Single(p => p.PartNumber == "99999");

        Assert.Multiple(() =>
        {
            Assert.That((part.YearFrom, part.YearTo, part.SetCount), Is.EqualTo(((int?)null, (int?)null, 0)));
            Assert.That(part.CategoryId, Is.Null);
            Assert.That(part.Colors, Is.Empty);
        });
    }

    [Test]
    public async Task Build_UnknownColor_IsSkipped()
    {
        var brick = (await BuildAsync()).Parts.Single(p => p.PartNumber == "3001");

        Assert.That(brick.Colors.Select(c => c.ColorId), Is.EqualTo(new[] { 4, 15, 71 }));
    }

    [Test]
    public async Task Build_PartImage_IsTheImageOfTheMostCommonColor()
    {
        var brick = (await BuildAsync()).Parts.Single(p => p.PartNumber == "3001");

        Assert.That(brick.ImageUrl, Is.EqualTo("https://cdn.example/3001-red.jpg"));
    }

    [Test]
    public async Task Build_QuotedNamesCategoriesAndColors_AreRead()
    {
        var snapshot = await BuildAsync(new Dictionary<int, int> { [4] = 5 });

        Assert.Multiple(() =>
        {
            Assert.That(snapshot.Parts.Single(p => p.PartNumber == "3062a").Name, Is.EqualTo("Brick, Round 1 x 1"));
            Assert.That(snapshot.Categories, Has.Count.EqualTo(3));
            Assert.That(snapshot.Colors.Single(c => c.Id == 4), Is.EqualTo(new ImportedColor(4, "Red", "C91A09", false, 5)));
            Assert.That(snapshot.Colors.Single(c => c.Id == 15).BrickLinkId, Is.Null);
        });
    }
}
