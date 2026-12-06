using BrickMind.Data.Sets;

namespace BrickMind.ApiService.Tests.Domain.Sets;

public class UserSetTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.NewGuid();

    [Test]
    public void Create_SetsAllFields()
    {
        var userSet = UserSet.Create(UserId, "75192-1", 2, "  Regalo  ", Now);

        Assert.Multiple(() =>
        {
            Assert.That(userSet.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(userSet.UserId, Is.EqualTo(UserId));
            Assert.That(userSet.SetNumber, Is.EqualTo("75192-1"));
            Assert.That(userSet.Quantity, Is.EqualTo(2));
            Assert.That(userSet.Notes, Is.EqualTo("Regalo"));
            Assert.That(userSet.CreatedAtUtc, Is.EqualTo(Now));
            Assert.That(userSet.UpdatedAtUtc, Is.EqualTo(Now));
        });
    }

    [Test]
    public void Create_GeneratesDistinctIds()
    {
        var first = UserSet.Create(UserId, "1-1", 1, null, Now);
        var second = UserSet.Create(UserId, "1-1", 1, null, Now);

        Assert.That(second.Id, Is.Not.EqualTo(first.Id));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void BlankNotes_AreStoredAsNull(string? notes)
    {
        Assert.That(UserSet.Create(UserId, "75192-1", 1, notes, Now).Notes, Is.Null);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(UserSet.MaxQuantity + 1)]
    public void InvalidQuantity_Throws(int quantity)
    {
        Assert.That(() => UserSet.Create(UserId, "75192-1", quantity, null, Now),
            Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [TestCase(1)]
    [TestCase(UserSet.MaxQuantity)]
    public void BoundaryQuantity_IsAccepted(int quantity)
    {
        Assert.That(UserSet.Create(UserId, "75192-1", quantity, null, Now).Quantity, Is.EqualTo(quantity));
    }

    [Test]
    public void Create_RequiresSetNumber()
    {
        Assert.That(() => UserSet.Create(UserId, " ", 1, null, Now), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Update_ChangesDataAndUpdatedAtOnly()
    {
        var userSet = UserSet.Create(UserId, "75192-1", 1, "Vecchia", Now);

        userSet.Update(5, "Nuova", Now.AddDays(3));

        Assert.Multiple(() =>
        {
            Assert.That(userSet.Quantity, Is.EqualTo(5));
            Assert.That(userSet.Notes, Is.EqualTo("Nuova"));
            Assert.That(userSet.CreatedAtUtc, Is.EqualTo(Now));
            Assert.That(userSet.UpdatedAtUtc, Is.EqualTo(Now.AddDays(3)));
        });
    }

    [Test]
    public void Update_InvalidQuantity_LeavesSetUnchanged()
    {
        var userSet = UserSet.Create(UserId, "75192-1", 2, "Note", Now);

        Assert.That(() => userSet.Update(0, "Altro", Now.AddDays(1)), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.Multiple(() =>
        {
            Assert.That(userSet.Quantity, Is.EqualTo(2));
            Assert.That(userSet.Notes, Is.EqualTo("Note"));
            Assert.That(userSet.UpdatedAtUtc, Is.EqualTo(Now));
        });
    }
}
