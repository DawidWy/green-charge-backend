using GreenCharge.Domain.Reservations;
using GreenCharge.Domain.Time;

namespace GreenCharge.Domain.Energy;

/// <summary>
/// Finds the cleanest charging window between tomorrow 00:00 and the day after tomorrow 24:00 UK time,
/// limited to the available data (the forecast usually ends around 17:00 the day after tomorrow).
/// </summary>
public sealed class ChargingWindowFinder(TimeProvider timeProvider)
{
    public const int MinHours = 1;
    public const int MaxHours = 6;
    public const string InvalidDurationCode = ErrorCodes.InvalidDuration;

    // Tolerance for rolling-sum rounding errors – on a tie the earlier window wins.
    private const double Epsilon = 1e-9;

    /// <summary>
    /// Returns the <paramref name="hours"/>-hour window with the highest average clean share,
    /// or <c>null</c> when the data has no contiguous run of that length.
    /// The window never spans a gap in the data or extends past the last interval.
    /// </summary>
    public ChargingWindow? Find(IEnumerable<HalfHourInterval> intervals, int hours) => Find(intervals, hours, []);

    /// <summary>
    /// Like <see cref="Find(IEnumerable{HalfHourInterval}, int)"/>, but the window never overlaps any of the
    /// <paramref name="busy"/> ranges (e.g. reservations of one charger). Busy intervals are treated as gaps.
    /// </summary>
    public ChargingWindow? Find(IEnumerable<HalfHourInterval> intervals, int hours, IReadOnlyCollection<TimeRange> busy)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        ArgumentNullException.ThrowIfNull(busy);

        if (hours is < MinHours or > MaxHours)
        {
            throw new DomainException(
                InvalidDurationCode,
                $"Charging duration must be between {MinHours} and {MaxHours} hours.");
        }

        DateOnly today = UkTime.Today(timeProvider);
        DateTimeOffset rangeStart = UkTime.StartOfDayUtc(today.AddDays(1));
        DateTimeOffset rangeEnd = UkTime.StartOfDayUtc(today.AddDays(3));

        List<HalfHourInterval> candidates = intervals
            .Where(i => i.StartUtc >= rangeStart && i.EndUtc <= rangeEnd)
            .Where(i => !busy.Any(b => b.Overlaps(new TimeRange(i.StartUtc, i.EndUtc))))
            .DistinctBy(i => i.StartUtc)
            .OrderBy(i => i.StartUtc)
            .ToList();

        return FindBest(candidates, size: hours * 2);
    }

    /// <summary>O(N) sliding window; the run resets at every gap in the data.</summary>
    private static ChargingWindow? FindBest(List<HalfHourInterval> sorted, int size)
    {
        int bestStart = -1;
        double bestSum = double.NegativeInfinity;
        int runStart = 0;
        double sum = 0;

        for (int i = 0; i < sorted.Count; i++)
        {
            if (i > 0 && sorted[i].StartUtc != sorted[i - 1].EndUtc)
            {
                runStart = i;
                sum = 0;
            }

            sum += sorted[i].CleanShare;
            int runLength = i - runStart + 1;

            if (runLength > size)
            {
                sum -= sorted[i - size].CleanShare;
            }

            if (runLength >= size && sum > bestSum + Epsilon)
            {
                bestSum = sum;
                bestStart = i - size + 1;
            }
        }

        if (bestStart < 0)
        {
            return null;
        }

        // Recompute the average so rolling-sum rounding errors don't leak into the result.
        List<HalfHourInterval> window = sorted.GetRange(bestStart, size);
        return new ChargingWindow(window[0].StartUtc, window[^1].EndUtc, window.Average(i => i.CleanShare));
    }
}
