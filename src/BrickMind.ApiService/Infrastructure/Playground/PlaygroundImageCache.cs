using BrickMind.ApiService.Shared;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BrickMind.ApiService.Infrastructure.Playground;

/// <summary>
/// Immagini SVG disegnate dal motore di costruzione (modello, passi, anteprime). Disegnarle richiede una
/// chiamata al motore (per l'anteprima anche una costruzione completa), mentre per una stessa versione del
/// progetto il risultato non cambia: si tengono in memoria, con un limite di spazio, e la chiave contiene
/// tutto ciò da cui dipende il disegno (versione, passo, pezzi disponibili, titolo).
/// Gli errori non vengono memorizzati: la richiesta successiva riprova.
/// </summary>
public sealed class PlaygroundImageCache : IDisposable
{
    internal static readonly TimeSpan SlidingExpiration = TimeSpan.FromMinutes(30);

    private readonly MemoryCache _cache;

    public PlaygroundImageCache(IOptions<PlaygroundOptions> options)
    {
        _cache = new MemoryCache(new MemoryCacheOptions
        {
            // Dimensione in byte (caratteri UTF-16): le voci meno usate escono quando si supera il limite.
            SizeLimit = Math.Max(1, options.Value.ImageCacheSizeMegabytes) * 1024L * 1024L
        });
    }

    public async Task<Result<string>> GetOrRenderAsync(string key, Func<Task<Result<string>>> render)
    {
        if (_cache.TryGetValue(key, out string? cached))
        {
            return cached!;
        }

        var result = await render();
        if (result.IsSuccess)
        {
            _cache.Set(key, result.Value, new MemoryCacheEntryOptions
            {
                Size = Math.Max(1, result.Value.Length * 2L),
                SlidingExpiration = SlidingExpiration
            });
        }

        return result;
    }

    public void Dispose() => _cache.Dispose();
}
