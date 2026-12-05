namespace GreenCharge.Domain.Energy;

/// <summary>Average energy mix for a single UK day.</summary>
/// <param name="Date">Date in the Europe/London time zone.</param>
/// <param name="Fuels">Average share of each of the 9 fuels, in percent.</param>
/// <param name="CleanShare">Average share of clean sources, in percent.</param>
/// <param name="IntervalCount">Number of intervals the averages were computed from.</param>
/// <param name="ExpectedIntervalCount">Number of intervals in a full day: 48, or 46/50 on clock-change days.</param>
/// <param name="IsComplete">Whether the day has complete data.</param>
/// <param name="IsCleanest">Whether this is the cleanest of the returned days (tie → earlier day).</param>
public sealed record DailyMix(
    DateOnly Date,
    IReadOnlyDictionary<FuelType, double> Fuels,
    double CleanShare,
    int IntervalCount,
    int ExpectedIntervalCount,
    bool IsComplete,
    bool IsCleanest);
