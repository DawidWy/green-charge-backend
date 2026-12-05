using GreenCharge.Domain.Time;

namespace GreenCharge.Domain.Energy;

/// <summary>
/// Half-hour energy mix interval. It belongs to the UK day in which its start (<c>from</c>) falls,
/// so the 23:30–00:00 interval is assigned to the previous day.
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

    /// <summary>Percentage share of each fuel. A missing fuel is treated as 0.</summary>
    public IReadOnlyDictionary<FuelType, double> Mix { get; }

    public DateTimeOffset EndUtc => StartUtc + Length;

    /// <summary>Sum of clean source shares, in percent.</summary>
    public double CleanShare => Mix.Where(static kv => kv.Key.IsClean()).Sum(static kv => kv.Value);

    /// <summary>Europe/London date on which the interval starts.</summary>
    public DateOnly UkDate => UkTime.ToUkDate(StartUtc);

    public double ShareOf(FuelType fuel) => Mix.GetValueOrDefault(fuel);
}
