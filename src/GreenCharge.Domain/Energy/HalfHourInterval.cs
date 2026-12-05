using GreenCharge.Domain.Time;

namespace GreenCharge.Domain.Energy;

/// <summary>
/// Półgodzinny interwał miksu energii. Należy do dnia (czasu UK), w którym leży jego początek
/// (<c>from</c>) – dzięki temu interwał 23:30–00:00 trafia do poprzedniego dnia.
/// </summary>
public sealed record HalfHourInterval
{
    public static readonly TimeSpan Length = TimeSpan.FromMinutes(30);

    public HalfHourInterval(DateTimeOffset startUtc, IReadOnlyDictionary<FuelType, double> mix)
    {
        if (startUtc.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("StartUtc must have a zero offset.", nameof(startUtc));
        }

        if (startUtc.Ticks % Length.Ticks != 0)
        {
            throw new ArgumentException("StartUtc must be aligned to a half hour.", nameof(startUtc));
        }

        ArgumentNullException.ThrowIfNull(mix);

        StartUtc = startUtc;
        Mix = mix;
    }

    public DateTimeOffset StartUtc { get; }

    /// <summary>Udział procentowy każdego paliwa. Brakujące paliwo traktowane jest jako 0</summary>
    public IReadOnlyDictionary<FuelType, double> Mix { get; }

    public DateTimeOffset EndUtc => StartUtc + Length;

    /// <summary>Suma udziałów czystych źródeł w procentach</summary>
    public double CleanShare => Mix.Where(static kv => kv.Key.IsClean()).Sum(static kv => kv.Value);

    /// <summary>Dzień w strefie Europe/London, w którym zaczyna się interwał</summary>
    public DateOnly UkDate => UkTime.ToUkDate(StartUtc);

    public double ShareOf(FuelType fuel) => Mix.GetValueOrDefault(fuel);
}
