using GreenCharge.Domain.Time;

namespace GreenCharge.Domain.Energy;

/// <summary>Computes the average energy mix for today, tomorrow and the day after (UK days).</summary>
public static class EnergyMixCalculator
{
    public const int DayCount = 3;

    /// <summary>
    /// Always returns 3 days starting from <paramref name="today"/>. An interval belongs to the day it starts on,
    /// so the previous day's 23:30–00:00 interval (prepended by the API) is ignored.
    /// </summary>
    public static IReadOnlyList<DailyMix> Calculate(IEnumerable<HalfHourInterval> intervals, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(intervals);

        DateOnly lastDay = today.AddDays(DayCount - 1);
        Dictionary<DateOnly, List<HalfHourInterval>> byDay = intervals
            .Where(i => i.UkDate >= today && i.UkDate <= lastDay)
            .DistinctBy(i => i.StartUtc)
            .GroupBy(i => i.UkDate)
            .ToDictionary(g => g.Key, g => g.ToList());

        List<DailyMix> days = Enumerable.Range(0, DayCount)
            .Select(offset => today.AddDays(offset))
            .Select(date => Average(date, byDay.GetValueOrDefault(date) ?? []))
            .ToList();

        return MarkCleanest(days);
    }

    private static DailyMix Average(DateOnly date, List<HalfHourInterval> intervals)
    {
        (DateTimeOffset start, DateTimeOffset end) = UkTime.DayRangeUtc(date);
        int expected = (int)((end - start) / HalfHourInterval.Length);
        int count = intervals.Count;

        Dictionary<FuelType, double> fuels = FuelTypes.All.ToDictionary(
            fuel => fuel,
            fuel => count == 0 ? 0 : intervals.Sum(i => i.ShareOf(fuel)) / count);

        double cleanShare = fuels.Where(kv => kv.Key.IsClean()).Sum(kv => kv.Value);

        return new DailyMix(date, fuels, cleanShare, count, expected, count == expected, IsCleanest: false);
    }

    private static List<DailyMix> MarkCleanest(List<DailyMix> days)
    {
        int cleanestIndex = -1;
        for (int i = 0; i < days.Count; i++)
        {
            if (days[i].IntervalCount > 0 && (cleanestIndex < 0 || days[i].CleanShare > days[cleanestIndex].CleanShare))
            {
                cleanestIndex = i;
            }
        }

        if (cleanestIndex >= 0)
        {
            days[cleanestIndex] = days[cleanestIndex] with { IsCleanest = true };
        }

        return days;
    }
}
