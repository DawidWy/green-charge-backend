using GreenCharge.Domain.Chargers;
using GreenCharge.Domain.Reservations;

namespace GreenCharge.Api.Endpoints;

public sealed record ChargerResponse(int Id, string Name, string Location, decimal PowerKw, string ConnectorType)
{
    public static ChargerResponse From(Charger charger) =>
        new(charger.Id, charger.Name, charger.Location, charger.PowerKw, charger.ConnectorType);
}

/// <summary>An occupied slot of a charger. <c>Id</c> is only revealed for the caller's own reservations.</summary>
public sealed record ChargerReservationResponse(Guid? Id, DateTimeOffset Start, DateTimeOffset End, bool IsMine)
{
    public static ChargerReservationResponse From(Reservation reservation, Guid clientId)
    {
        bool isMine = reservation.ClientId == clientId;
        return new(isMine ? reservation.Id : null, reservation.StartUtc, reservation.EndUtc, isMine);
    }
}

public sealed record ChargerReservationsResponse(
    int ChargerId,
    DateTimeOffset From,
    DateTimeOffset To,
    IReadOnlyList<ChargerReservationResponse> Reservations);

public sealed class CreateReservationRequest
{
    public required int ChargerId { get; init; }

    /// <summary>Start instant with an offset, aligned to :00 or :30, not in the past.</summary>
    public required DateTimeOffset Start { get; init; }

    /// <summary>Whole hours, 1–6.</summary>
    public required int DurationHours { get; init; }
}

public sealed record ReservationResponse(
    Guid Id,
    int ChargerId,
    string? ChargerName,
    DateTimeOffset Start,
    DateTimeOffset End,
    int DurationHours,
    string Status,
    DateTimeOffset CreatedAt)
{
    public static ReservationResponse From(Reservation reservation, string? chargerName = null) => new(
        reservation.Id,
        reservation.ChargerId,
        chargerName ?? reservation.Charger?.Name,
        reservation.StartUtc,
        reservation.EndUtc,
        reservation.DurationHours,
        reservation.Status.ToString(),
        reservation.CreatedAtUtc);
}

/// <summary>An existing reservation that collides with the requested time (409 <c>conflicts</c> item).</summary>
public sealed record ConflictResponse(DateTimeOffset Start, DateTimeOffset End);
