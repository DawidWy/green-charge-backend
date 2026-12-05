namespace GreenCharge.Domain.Reservations;

/// <summary>The reservation request breaks one or more <see cref="ReservationRules"/>; <c>code</c> is the first error's code.</summary>
public sealed class ReservationValidationException(IReadOnlyList<ReservationError> errors)
    : DomainException(errors[0].Code, errors[0].Message)
{
    public IReadOnlyList<ReservationError> Errors { get; } = errors;
}

/// <summary>The requested time collides with active reservations on the same charger.</summary>
public sealed class ReservationConflictException(IReadOnlyList<TimeRange> conflicts, DateTimeOffset nextFreeStart)
    : DomainException(ErrorCodes.ReservationConflict, "The charger is already reserved for part of the requested time.")
{
    public IReadOnlyList<TimeRange> Conflicts { get; } = conflicts;

    /// <summary>Earliest start at which a reservation of the same length fits.</summary>
    public DateTimeOffset NextFreeStart { get; } = nextFreeStart;
}
