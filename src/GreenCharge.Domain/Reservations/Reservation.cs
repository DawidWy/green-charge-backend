using GreenCharge.Domain.Chargers;

namespace GreenCharge.Domain.Reservations;

/// <summary>A charger booked by one client for <c>[StartUtc, EndUtc)</c>. Cancelling is a soft delete.</summary>
public sealed class Reservation
{
    public Guid Id { get; init; }

    public int ChargerId { get; init; }

    public Charger? Charger { get; init; }

    /// <summary>Anonymous client identifier sent in the <c>X-Client-Id</c> header.</summary>
    public Guid ClientId { get; init; }

    public DateTimeOffset StartUtc { get; init; }

    public DateTimeOffset EndUtc { get; init; }

    public ReservationStatus Status { get; private set; } = ReservationStatus.Active;

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public int DurationHours => (int)(EndUtc - StartUtc).TotalHours;

    public TimeRange Range => new(StartUtc, EndUtc);

    public static Reservation Create(int chargerId, Guid clientId, DateTimeOffset start, int durationHours, DateTimeOffset now)
    {
        DateTimeOffset startUtc = start.ToUniversalTime();

        return new Reservation
        {
            Id = Guid.CreateVersion7(now),
            ChargerId = chargerId,
            ClientId = clientId,
            StartUtc = startUtc,
            EndUtc = startUtc.AddHours(durationHours),
            CreatedAtUtc = now.ToUniversalTime(),
        };
    }

    /// <summary>Cancels the reservation. Cancelling twice is a no-op; a reservation that has already started cannot be cancelled.</summary>
    public void Cancel(DateTimeOffset now)
    {
        if (Status == ReservationStatus.Cancelled)
        {
            return;
        }

        if (StartUtc <= now)
        {
            throw new DomainException(
                ErrorCodes.ReservationAlreadyStarted,
                "A reservation that has already started cannot be cancelled.");
        }

        Status = ReservationStatus.Cancelled;
        CancelledAtUtc = now.ToUniversalTime();
    }
}
