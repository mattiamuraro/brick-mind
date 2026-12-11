namespace BrickMind.Data.Parts;

/// <summary>
/// Stato dell'importazione del catalogo dei pezzi (una sola riga, <see cref="SingletonId"/>).
/// <para>
/// Fa anche da lock tra più istanze dell'API: chi aggiorna <see cref="LeaseUntilUtc"/> da scaduto a futuro
/// esegue l'importazione, gli altri la saltano. Se un'istanza termina a metà il lease scade da solo.
/// </para>
/// </summary>
public sealed class PartsImportState
{
    public const int SingletonId = 1;
    public const int SignatureMaxLength = 1000;
    public const int ErrorMaxLength = 1000;

    // Richiesto da EF Core (e dal seed della riga).
    private PartsImportState()
    {
    }

    public int Id { get; private set; } = SingletonId;

    public DateTime? LeaseUntilUtc { get; private set; }

    /// <summary>Ultimo controllo della sorgente (anche se i dati non erano cambiati).</summary>
    public DateTime? LastCheckedUtc { get; private set; }

    /// <summary>Ultima importazione completata: data di aggiornamento del catalogo mostrata all'utente.</summary>
    public DateTime? LastImportedUtc { get; private set; }

    /// <summary>Impronta dei file della sorgente all'ultima importazione: se non cambia, non si reimporta.</summary>
    public string? SourceSignature { get; private set; }

    public int PartCount { get; private set; }

    public int ColorCount { get; private set; }

    public string? LastError { get; private set; }

    public DateTime? LastErrorUtc { get; private set; }

    public void MarkUnchanged(DateTime nowUtc)
    {
        LastCheckedUtc = nowUtc;
        LastError = null;
    }

    public void MarkImported(DateTime nowUtc, string? signature, int partCount, int colorCount)
    {
        LastCheckedUtc = nowUtc;
        LastImportedUtc = nowUtc;
        SourceSignature = signature is { Length: <= SignatureMaxLength } ? signature : null;
        PartCount = partCount;
        ColorCount = colorCount;
        LastError = null;
    }

    public void MarkFailed(DateTime nowUtc, string error)
    {
        LastCheckedUtc = nowUtc;
        LastError = CatalogPart.Truncate(error, ErrorMaxLength);
        LastErrorUtc = nowUtc;
    }
}
