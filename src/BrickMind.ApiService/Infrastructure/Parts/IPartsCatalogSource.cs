namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>Sorgente del catalogo completo dei pezzi, letta dal servizio di importazione.</summary>
public interface IPartsCatalogSource
{
    /// <summary>Nome mostrato all'utente (attribuzione della fonte).</summary>
    string Name { get; }

    /// <summary>
    /// Impronta della versione corrente dei dati (es. gli ETag dei file): se è uguale a quella dell'ultima
    /// importazione non serve reimportare. <c>null</c> se non determinabile (si importa sempre).
    /// </summary>
    Task<string?> GetSignatureAsync(CancellationToken cancellationToken);

    Task<PartsCatalogSnapshot> LoadAsync(CancellationToken cancellationToken);
}
