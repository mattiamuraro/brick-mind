using Microsoft.AspNetCore.Identity;

namespace BrickMind.Data.Users;

public sealed class User : IdentityUser<Guid>
{
    public const int DisplayNameMaxLength = 100;

    // Richiesto da EF Core / Identity.
    private User()
    {
    }

    public string DisplayName { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    public static User Create(string email, string displayName, DateTime createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);

        return new User
        {
            Id = Guid.CreateVersion7(),
            UserName = email.Trim(),
            Email = email.Trim(),
            DisplayName = displayName.Trim(),
            CreatedAtUtc = createdAtUtc
        };
    }
}
