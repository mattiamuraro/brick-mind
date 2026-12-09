namespace BrickMind.Data.Playground;

public enum PlaygroundMessageRole
{
    User = 0,
    Assistant = 1
}

/// <summary>Messaggio della conversazione tra l'utente e il portale in un progetto del Playground.</summary>
public sealed class PlaygroundMessage
{
    public const int ContentMaxLength = 8000;

    // Richiesto da EF Core.
    private PlaygroundMessage()
    {
    }

    public Guid Id { get; private set; }

    public Guid ProjectId { get; private set; }

    /// <summary>Posizione nella conversazione, a partire da 1.</summary>
    public int Sequence { get; private set; }

    public PlaygroundMessageRole Role { get; private set; }

    public string Content { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    internal static PlaygroundMessage Create(
        Guid projectId,
        int sequence,
        PlaygroundMessageRole role,
        string content,
        DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        var trimmed = content.Trim();
        return new PlaygroundMessage
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            Sequence = sequence,
            Role = role,
            Content = trimmed.Length <= ContentMaxLength ? trimmed : trimmed[..ContentMaxLength],
            CreatedAtUtc = nowUtc
        };
    }
}
