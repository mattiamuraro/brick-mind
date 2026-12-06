namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Deduce se un set è ancora in commercio a partire dai dati di Brickset.
/// </summary>
public static class SetAvailability
{
    /// <summary>Oltre questo periodo dal lancio, senza altre informazioni, la disponibilità è considerata ignota.</summary>
    public static readonly TimeSpan TypicalShelfLife = TimeSpan.FromDays(3 * 365);

    public static bool? Evaluate(BricksetSet set, DateTime nowUtc)
    {
        if (set.Availability?.Contains("retired", StringComparison.OrdinalIgnoreCase) == true)
        {
            return false;
        }

        // Data di uscita dal mercato nota: decide lei.
        if (set.ExitDate is { } exitDate)
        {
            return exitDate > nowUtc;
        }

        // In vendita su LEGO.com in almeno una regione (prima disponibilità nota, nessuna fine).
        var regions = set.LegoCom?.Values ?? Enumerable.Empty<BricksetRegionInfo>();
        if (regions.Any(r => r.DateFirstAvailable <= nowUtc && r.DateLastAvailable is null))
        {
            return true;
        }

        // Lanciato di recente e nessuna data di uscita: verosimilmente ancora in commercio.
        if (set.LaunchDate is { } launchDate && launchDate <= nowUtc && nowUtc - launchDate < TypicalShelfLife)
        {
            return true;
        }

        return null;
    }
}
