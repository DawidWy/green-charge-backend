using GreenCharge.Api.Clients;
using GreenCharge.Domain;
using GreenCharge.Domain.Chargers;
using GreenCharge.Domain.Reservations;
using GreenCharge.Domain.Time;
using GreenCharge.Infrastructure.Reservations;

using Microsoft.AspNetCore.Http.HttpResults;

namespace GreenCharge.Api.Endpoints;

public static class ChargerEndpoints
{
    /// <summary>Longest range a client may ask for in one call.</summary>
    public static readonly TimeSpan MaxRange = TimeSpan.FromDays(31);

    /// <summary>Default range when <c>from</c>/<c>to</c> are omitted: today 00:00 UK time plus three days (the forecast horizon).</summary>
    public static readonly TimeSpan DefaultRange = TimeSpan.FromDays(3);

    public static IEndpointRouteBuilder MapChargerEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder chargers = app.MapGroup("/api/chargers").WithTags("Chargers");

        chargers.MapGet("/", GetChargers)
            .WithName("GetChargers")
            .WithSummary("All chargers.");

        chargers.MapGet("/{id:int}", GetCharger)
            .WithName("GetCharger")
            .WithSummary("One charger.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        chargers.MapGet("/{id:int}/reservations", GetChargerReservations)
            .WithName("GetChargerReservations")
            .WithSummary("Active reservations of a charger overlapping [from, to); isMine marks the caller's own.")
            .RequireClientId()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<Ok<List<ChargerResponse>>> GetChargers(
        ReservationService service,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Charger> chargers = await service.GetChargersAsync(cancellationToken);
        return TypedResults.Ok(chargers.Select(ChargerResponse.From).ToList());
    }

    private static async Task<Ok<ChargerResponse>> GetCharger(
        int id,
        ReservationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(ChargerResponse.From(await service.GetChargerAsync(id, cancellationToken)));

    /// <param name="from">Range start (inclusive, ISO 8601 with offset). Default: today 00:00 UK time.</param>
    /// <param name="to">Range end (exclusive). Default: <c>from</c> + 3 days. At most 31 days after <c>from</c>.</param>
    private static async Task<Ok<ChargerReservationsResponse>> GetChargerReservations(
        int id,
        DateTimeOffset? from,
        DateTimeOffset? to,
        HttpContext httpContext,
        ReservationService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        DateTimeOffset start = (from ?? UkTime.StartOfDayUtc(UkTime.Today(timeProvider))).ToUniversalTime();
        DateTimeOffset end = (to ?? start + DefaultRange).ToUniversalTime();

        if (end <= start || end - start > MaxRange)
        {
            throw new DomainException(
                ErrorCodes.InvalidRange,
                $"'to' must be after 'from' and at most {MaxRange.TotalDays} days later.");
        }

        Guid clientId = httpContext.GetClientId();

        IReadOnlyList<Reservation> reservations =
            await service.GetChargerReservationsAsync(id, new TimeRange(start, end), cancellationToken);

        return TypedResults.Ok(new ChargerReservationsResponse(
            id,
            start,
            end,
            reservations.Select(r => ChargerReservationResponse.From(r, clientId)).ToList()));
    }
}
