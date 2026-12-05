using GreenCharge.Domain.Energy;
using GreenCharge.Infrastructure.CarbonIntensity;

namespace GreenCharge.Api.Endpoints;

/// <summary>Average energy mix for one UK day. Shares are percentages rounded to 2 decimals.</summary>
public sealed record DailyMixResponse(
    DateOnly Date,
    IReadOnlyDictionary<string, double> Fuels,
    double CleanShare,
    int IntervalCount,
    int ExpectedIntervalCount,
    bool IsComplete,
    bool IsCleanest)
{
    public static DailyMixResponse From(DailyMix day) => new(
        day.Date,
        Contracts.Fuels(day.Fuels),
        Contracts.Round(day.CleanShare),
        day.IntervalCount,
        day.ExpectedIntervalCount,
        day.IsComplete,
        day.IsCleanest);
}

/// <param name="IsStale">The Carbon Intensity API failed and the data comes from an older cache entry.</param>
public sealed record EnergyMixResponse(IReadOnlyList<DailyMixResponse> Days, DateTimeOffset FetchedAt, bool IsStale);

public sealed record IntervalResponse(
    DateTimeOffset From,
    DateTimeOffset To,
    double CleanShare,
    IReadOnlyDictionary<string, double> Mix)
{
    public static IntervalResponse Create(HalfHourInterval interval) => new(
        interval.StartUtc,
        interval.EndUtc,
        Contracts.Round(interval.CleanShare),
        Contracts.Fuels(interval.Mix));
}

public sealed record IntervalsResponse(IReadOnlyList<IntervalResponse> Intervals, DateTimeOffset FetchedAt, bool IsStale);

/// <summary>Cleanest charging window <c>[Start, End)</c> in UTC.</summary>
public sealed record ChargingWindowResponse(
    DateTimeOffset Start,
    DateTimeOffset End,
    int Hours,
    double CleanShare,
    DateTimeOffset FetchedAt,
    bool IsStale)
{
    public static ChargingWindowResponse From(ChargingWindow window, int hours, IntervalsSnapshot snapshot) => new(
        window.StartUtc,
        window.EndUtc,
        hours,
        Contracts.Round(window.CleanShare),
        snapshot.FetchedAt,
        snapshot.IsStale);
}

internal static class Contracts
{
    public static double Round(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>All 9 fuels keyed by their API name; missing fuels are reported as 0.</summary>
    public static IReadOnlyDictionary<string, double> Fuels(IReadOnlyDictionary<FuelType, double> mix) =>
        FuelTypes.All.ToDictionary(f => f.ToApiName(), f => Round(mix.GetValueOrDefault(f)));
}
