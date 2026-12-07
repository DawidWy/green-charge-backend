using GreenCharge.Domain;
using GreenCharge.Domain.Energy;
using GreenCharge.Domain.Reservations;
using GreenCharge.Domain.Time;
using GreenCharge.Infrastructure.CarbonIntensity;
using GreenCharge.Infrastructure.Reservations;

using Microsoft.AspNetCore.Http.HttpResults;

namespace GreenCharge.Api.Endpoints;

public static class EnergyEndpoints
{
    public static IEndpointRouteBuilder MapEnergyEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder api = app.MapGroup("/api").WithTags("Energy");

        api.MapGet("/energy-mix", GetEnergyMix)
            .WithName("GetEnergyMix")
            .WithSummary("Average energy mix for today, tomorrow and the day after (UK days).")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/energy-mix/intervals", GetIntervals)
            .WithName("GetEnergyMixIntervals")
            .WithSummary("Half-hour intervals from today 00:00 UK time to the end of the forecast.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/charging-window", GetChargingWindow)
            .WithName("GetChargingWindow")
            .WithSummary("Cleanest window of 1–6 hours between tomorrow 00:00 and the day after 24:00 (UK time).")
            .WithDescription("With `chargerId`, the window skips times already reserved on that charger.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<Ok<EnergyMixResponse>> GetEnergyMix(
        EnergyIntervalsProvider provider,
        CancellationToken cancellationToken)
    {
        IntervalsSnapshot snapshot = await provider.GetAsync(cancellationToken);

        IReadOnlyList<DailyMix> days = EnergyMixCalculator.Calculate(snapshot.Intervals, snapshot.UkDate);

        return TypedResults.Ok(new EnergyMixResponse(
            days.Select(DailyMixResponse.From).ToList(),
            snapshot.FetchedAt,
            snapshot.IsStale));
    }

    private static async Task<Ok<IntervalsResponse>> GetIntervals(
        EnergyIntervalsProvider provider,
        CancellationToken cancellationToken)
    {
        IntervalsSnapshot snapshot = await provider.GetAsync(cancellationToken);

        return TypedResults.Ok(new IntervalsResponse(
            snapshot.Intervals.Select(IntervalResponse.Create).ToList(),
            snapshot.FetchedAt,
            snapshot.IsStale));
    }

    /// <param name="hours">Charging duration in whole hours, 1–6.</param>
    /// <param name="chargerId">Optional charger; its active reservations are excluded from the window.</param>
    private static async Task<Ok<ChargingWindowResponse>> GetChargingWindow(
        int? hours,
        int? chargerId,
        EnergyIntervalsProvider provider,
        ChargingWindowFinder finder,
        TimeProvider timeProvider,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (hours is null)
        {
            throw new DomainException(ErrorCodes.InvalidDuration, "Query parameter 'hours' (1–6) is required.");
        }

        // Validate before calling the Carbon API, so a bad request never waits for (or fails on) the upstream.
        if (hours is < ChargingWindowFinder.MinHours or > ChargingWindowFinder.MaxHours)
        {
            throw new DomainException(
                ErrorCodes.InvalidDuration,
                $"Charging duration must be between {ChargingWindowFinder.MinHours} and {ChargingWindowFinder.MaxHours} hours.");
        }

        // Also before the Carbon API: an unknown charger is a 404 regardless of the forecast.
        // Resolved only when needed, so the energy endpoints keep working without the database.
        IReadOnlyList<TimeRange> busy = chargerId is null
            ? []
            : await httpContext.RequestServices.GetRequiredService<ReservationService>()
                .GetBusyRangesAsync(chargerId.Value, SearchRange(timeProvider), cancellationToken);

        IntervalsSnapshot snapshot = await provider.GetAsync(cancellationToken);

        ChargingWindow window = finder.Find(snapshot.Intervals, hours.Value, busy)
            ?? throw new DomainException(
                ErrorCodes.ChargingWindowNotFound,
                chargerId is null
                    ? $"The forecast has no continuous {hours}-hour window between tomorrow and the day after."
                    : $"Charger {chargerId} has no free continuous {hours}-hour window between tomorrow and the day after.");

        return TypedResults.Ok(ChargingWindowResponse.From(window, hours.Value, snapshot));
    }

    /// <summary>Covers the whole search range of <see cref="ChargingWindowFinder"/> (tomorrow and the day after, UK time).</summary>
    private static TimeRange SearchRange(TimeProvider timeProvider)
    {
        DateOnly today = UkTime.Today(timeProvider);
        return new TimeRange(
            UkTime.StartOfDayUtc(today.AddDays(1)),
            UkTime.StartOfDayUtc(today.AddDays(3)));
    }
}
