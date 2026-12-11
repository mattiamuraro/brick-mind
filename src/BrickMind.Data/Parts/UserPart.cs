using BrickMind.Data.Users;

namespace BrickMind.Data.Parts;

/// <summary>
/// Pezzi sfusi posseduti dall'utente (comprati singolarmente, recuperati, avanzati...), in aggiunta a quelli
/// contenuti nei set della collezione. Una riga per pezzo e colore.
/// </summary>
public sealed class UserPart
{
    public const int MaxQuantity = 99_999;

    // Richiesto da EF Core.
    private UserPart()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public User? User { get; private set; }

    public string PartNumber { get; private set; } = string.Empty;

    public int ColorId { get; private set; }

    public CatalogPartColor? PartColor { get; private set; }

    public int Quantity { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static UserPart Create(Guid userId, string partNumber, int colorId, int quantity, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partNumber);

        var part = new UserPart
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            PartNumber = partNumber,
            ColorId = colorId
        };
        part.SetQuantity(quantity, nowUtc);
        return part;
    }

    public void SetQuantity(int quantity, DateTime nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, MaxQuantity);

        Quantity = quantity;
        UpdatedAtUtc = nowUtc;
    }
}
