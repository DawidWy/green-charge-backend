namespace GreenCharge.Domain.Reservations;

/// <summary>Stored as text; the database exclusion constraint only applies to <see cref="Active"/> rows.</summary>
public enum ReservationStatus
{
    Active,
    Cancelled,
}
