using System.IO.Compression;
using System.Text;
using BrickMind.ApiService.Infrastructure.Catalog;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Parts;

/// <summary>
/// Esportazioni pubbliche di Rebrickable (https://rebrickable.com/downloads/): file CSV compressi, rigenerati ogni
/// giorno, con tutti i pezzi, colori, codici elemento e inventari dei set dal 1949 a oggi. Non richiedono la chiave API.
/// <para>
/// La chiave API (se configurata) serve solo a leggere la corrispondenza tra i colori Rebrickable e quelli di
/// BrickLink, usata per la disponibilità sul mercato: se manca o fallisce l'importazione prosegue senza.
/// </para>
/// </summary>
public sealed class RebrickablePartsCatalogSource(
    HttpClient httpClient,
    RebrickableClient rebrickable,
    IOptions<CatalogOptions> catalogOptions,
    ILogger<RebrickablePartsCatalogSource> logger) : IPartsCatalogSource
{
    /// <summary>
    /// Tempo massimo per scaricare ed elaborare tutti i file. La resilienza del client limita l'attesa delle
    /// intestazioni; la lettura in streaming del contenuto è limitata da qui (un download bloccato non resta appeso).
    /// </summary>
    internal static readonly TimeSpan LoadTimeout = TimeSpan.FromMinutes(30);

    public string Name => "Rebrickable";

    public async Task<string?> GetSignatureAsync(CancellationToken cancellationToken)
    {
        var signature = new StringBuilder();
        foreach (var file in RebrickableCatalogBuilder.Files)
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, FileName(file));
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var version = response.Headers.ETag?.Tag ?? response.Content.Headers.LastModified?.ToString("O");
            if (version is null)
            {
                return null;
            }

            signature.Append(file).Append('=').Append(version).Append(';');
        }

        return signature.ToString();
    }

    public async Task<PartsCatalogSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(LoadTimeout);

        try
        {
            var brickLinkColors = await GetBrickLinkColorIdsAsync(timeout.Token);
            return await RebrickableCatalogBuilder.BuildAsync(OpenAsync, brickLinkColors, timeout.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Esportazioni Rebrickable non lette entro {LoadTimeout}.", ex);
        }
    }

    internal static string FileName(string file) => $"{file}.csv.gz";

    /// <summary>Il file viene decompresso mentre si scarica: nessun file temporaneo e memoria costante.</summary>
    private async Task<TextReader> OpenAsync(string file, CancellationToken cancellationToken)
    {
        var response = await httpClient.GetAsync(FileName(file), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        try
        {
            response.EnsureSuccessStatusCode();
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return new ResponseReader(response, new GZipStream(stream, CompressionMode.Decompress));
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private async Task<IReadOnlyDictionary<int, int>?> GetBrickLinkColorIdsAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(catalogOptions.Value.RebrickableApiKey))
        {
            return null;
        }

        try
        {
            return await rebrickable.GetBrickLinkColorIdsAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Corrispondenza dei colori con BrickLink non disponibile: si mantiene quella già salvata");
            return null;
        }
    }

    /// <summary>Lettore che, alla chiusura, rilascia anche la risposta HTTP.</summary>
    private sealed class ResponseReader(HttpResponseMessage response, Stream stream)
        : StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 64 * 1024)
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                response.Dispose();
            }
        }
    }
}
