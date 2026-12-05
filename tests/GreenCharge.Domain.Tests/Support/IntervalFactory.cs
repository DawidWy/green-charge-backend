using GreenCharge.Domain.Energy;
using GreenCharge.Domain.Time;

namespace GreenCharge.Domain.Tests.Support;

/// <summary>Builds test intervals with a given clean energy share.</summary>
internal static class IntervalFactory
{
    /// <summary>Interval with mix: wind = <paramref name="cleanShare"/>, gas = the rest up to 100%.</summary>
    public static HalfHourInterval Interval(DateTimeOffset startUtc, double cleanShare) =>
        new(startUtc, new Dictionary<FuelType, double>
        {
            [FuelType.Wind] = cleanShare,
            [FuelType.Gas] = 100 - cleanShare,
        });

    /// <summary>Consecutive intervals from <paramref name="startUtc"/>, one per value.</summary>
    public static List<HalfHourInterval> Sequence(DateTimeOffset startUtc, params double[] cleanShares) =>
        cleanShares
            .Select((share, i) => Interval(startUtc + (HalfHourInterval.Length * i), share))
            .ToList();

    /// <summary>All intervals of a UK day (46, 48 or 50) with a constant clean share.</summary>
    public static List<HalfHourInterval> FullDay(DateOnly ukDate, double cleanShare)
    {
        (DateTimeOffset start, DateTimeOffset end) = UkTime.DayRangeUtc(ukDate);
        int count = (int)((end - start) / HalfHourInterval.Length);
        return Sequence(start, Enumerable.Repeat(cleanShare, count).ToArray());
    }

    public static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);
}
