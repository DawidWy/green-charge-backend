using System.Text;

using GreenCharge.Api.Clients;
using GreenCharge.Api.Export;
using GreenCharge.Domain.Reservations;
using GreenCharge.Infrastructure.Reservations;

using Microsoft.AspNetCore.Http.HttpResults;

namespace GreenCharge.Api.Endpoints;

public static class ReservationEndpoints
{
    public static IEndpointRouteBuilder MapReservationEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder reservations = app.MapGroup("/api/reservations")
            .WithTags("Reservations")
            .RequireClientId()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        reservations.MapPost("/", CreateReservation)
            .WithName("CreateReservation")
            .WithSummary("Reserves a charger. 409 lists the colliding reservations and the next free start.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        reservations.MapGet("/mine", GetMine)
            .WithName("GetMyReservations")
            .WithSummary("The caller's active reservations that have not ended yet.");

        reservations.MapGet("/mine/export.ics", ExportIcs)
            .WithName("ExportMyReservationsIcs")
            .WithSummary("The caller's upcoming reservations as an iCalendar file.")
            .Produces<string>(StatusCodes.Status200OK, "text/calendar");

        reservations.MapGet("/mine/export.csv", ExportCsv)
            .WithName("ExportMyReservationsCsv")
            .WithSummary("The caller's upcoming reservations as CSV.")
            .Produces<string>(StatusCodes.Status200OK, "text/csv");

        reservations.MapDelete("/{id:guid}", CancelReservation)
            .WithName("CancelReservation")
            .WithSummary("Cancels (soft-deletes) the caller's reservation. Only reservations that have not started yet.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<Created<ReservationResponse>> CreateReservation(
        CreateReservationRequest request,
        HttpContext httpContext,
        ReservationService service,
        CancellationToken cancellationToken)
    {
        Reservation reservation = await service.CreateAsync(
            httpContext.GetClientId(),
            request.ChargerId,
            request.Start,
            request.DurationHours,
            cancellationToken);

        return TypedResults.Created("/api/reservations/mine", ReservationResponse.From(reservation));
    }

    private static async Task<Ok<List<ReservationResponse>>> GetMine(
        HttpContext httpContext,
        ReservationService service,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Reservation> mine = await service.GetMineAsync(httpContext.GetClientId(), cancellationToken);
        return TypedResults.Ok(mine.Select(r => ReservationResponse.From(r)).ToList());
    }

    private static async Task<FileContentHttpResult> ExportIcs(
        HttpContext httpContext,
        ReservationService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Reservation> mine = await service.GetMineAsync(httpContext.GetClientId(), cancellationToken);
        string ics = ICalendarWriter.Write(mine, timeProvider.GetUtcNow());

        return TypedResults.File(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", "greencharge-reservations.ics");
    }

    private static async Task<FileContentHttpResult> ExportCsv(
        HttpContext httpContext,
        ReservationService service,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Reservation> mine = await service.GetMineAsync(httpContext.GetClientId(), cancellationToken);

        // UTF-8 BOM so Excel detects the encoding.
        byte[] csv = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(CsvWriter.Write(mine))];

        return TypedResults.File(csv, "text/csv; charset=utf-8", "greencharge-reservations.csv");
    }

    private static async Task<NoContent> CancelReservation(
        Guid id,
        HttpContext httpContext,
        ReservationService service,
        CancellationToken cancellationToken)
    {
        await service.CancelAsync(httpContext.GetClientId(), id, cancellationToken);
        return TypedResults.NoContent();
    }
}
