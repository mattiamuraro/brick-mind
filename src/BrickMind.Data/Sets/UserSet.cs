using BrickMind.Data.Users;

namespace BrickMind.Data.Sets;

/// <summary>Set registrato nella collezione di un utente.</summary>
public sealed class UserSet
{
    public const int NotesMaxLength = 2000;
    public const int MaxQuantity = 999;

    // Richiesto da EF Core.
    private UserSet()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public User? User { get; private set; }

    public string SetNumber { get; private set; } = string.Empty;

    public CatalogSet? Set { get; private set; }

    /// <summary>Quante copie del set possiede l'utente.</summary>
    public int Quantity { get; private set; }

    public string? Notes { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static UserSet Create(Guid userId, string setNumber, int quantity, string? notes, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(setNumber);

        var userSet = new UserSet
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            SetNumber = setNumber,
            CreatedAtUtc = nowUtc
        };
        userSet.Update(quantity, notes, nowUtc);
        return userSet;
    }

    public void Update(int quantity, string? notes, DateTime nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, MaxQuantity);

        Quantity = quantity;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedAtUtc = nowUtc;
    }
}
