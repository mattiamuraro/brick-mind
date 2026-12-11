using BrickMind.ApiService.Features.Parts;
using BrickMind.ApiService.Shared;
using Microsoft.EntityFrameworkCore;

namespace BrickMind.ApiService.Tests.Features.Parts;

public class SetLoosePartQuantityTests : PartsTestContext
{
    private async Task<Result<SetLoosePartQuantity.Response>> SetAsync(string partNumber, int colorId, int quantity)
    {
        await using var context = Database.CreateContext();
        var handler = new SetLoosePartQuantity.Handler(context, new SetLoosePartQuantity.Validator(), Clock);
        return await handler.HandleAsync(UserId, partNumber, colorId, new SetLoosePartQuantity.Command(quantity), CancellationToken.None);
    }

    private async Task<int?> StoredAsync(string partNumber, int colorId)
    {
        await using var context = Database.CreateContext();
        return await context.UserParts
            .Where(p => p.UserId == UserId && p.PartNumber == partNumber && p.ColorId == colorId)
            .Select(p => (int?)p.Quantity)
            .SingleOrDefaultAsync();
    }

    [Test]
    public async Task Set_NewQuantity_AddsLoosePartsAndReturnsTheOwnedTotal()
    {
        await AddOwnedSetAsync("1-1", 2, SetPart("3001", "Brick 2 x 4", "Red", 3));

        var result = await SetAsync("3001", 4, 5);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Value, Is.EqualTo(new SetLoosePartQuantity.Response("3001", 4, new GetPart.Owned(6, 5, 11))));
            Assert.That(await StoredAsync("3001", 4), Is.EqualTo(5));
        });
    }

    [Test]
    public async Task Set_ExistingQuantity_UpdatesIt()
    {
        await AddLooseAsync("3001", 4, 5);

        await SetAsync("3001", 4, 12);

        Assert.That(await StoredAsync("3001", 4), Is.EqualTo(12));
    }

    [Test]
    public async Task Set_Zero_RemovesTheLooseParts()
    {
        await AddLooseAsync("3001", 4, 5);

        var result = await SetAsync("3001", 4, 0);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Value.Owned, Is.EqualTo(new GetPart.Owned(0, 0, 0)));
            Assert.That(await StoredAsync("3001", 4), Is.Null);
        });
    }

    [TestCase("3001", 71)]
    [TestCase("nope", 4)]
    public async Task Set_UnknownPartOrColor_IsNotFound(string partNumber, int colorId)
    {
        var result = await SetAsync(partNumber, colorId, 1);

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
    }

    [TestCase(-1)]
    [TestCase(100_000)]
    public async Task Set_OutOfRangeQuantity_IsInvalid(int quantity)
    {
        var result = await SetAsync("3001", 4, quantity);

        Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Validation));
    }
}
