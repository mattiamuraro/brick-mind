using BrickMind.Data.Users;

namespace BrickMind.ApiService.Tests.Domain;

public class UserTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 10, 30, 0, DateTimeKind.Utc);

    [Test]
    public void Create_TrimsInputAndUsesEmailAsUserName()
    {
        var user = User.Create("  mario@example.com ", "  Mario  ", Now);

        Assert.Multiple(() =>
        {
            Assert.That(user.Email, Is.EqualTo("mario@example.com"));
            Assert.That(user.UserName, Is.EqualTo("mario@example.com"));
            Assert.That(user.DisplayName, Is.EqualTo("Mario"));
            Assert.That(user.CreatedAtUtc, Is.EqualTo(Now));
            Assert.That(user.Id, Is.Not.EqualTo(Guid.Empty));
        });
    }

    [Test]
    public void Create_GeneratesDistinctIds()
    {
        var first = User.Create("a@example.com", "A", Now);
        var second = User.Create("b@example.com", "B", Now);

        Assert.That(first.Id, Is.Not.EqualTo(second.Id));
    }

    [TestCase("", "Mario")]
    [TestCase("   ", "Mario")]
    [TestCase("mario@example.com", "")]
    [TestCase("mario@example.com", "   ")]
    public void Create_WithBlankEmailOrDisplayName_Throws(string email, string displayName)
    {
        Assert.Throws<ArgumentException>(() => User.Create(email, displayName, Now));
    }
}
