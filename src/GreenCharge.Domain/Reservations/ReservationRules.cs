using GreenCharge.Domain.Energy;

namespace GreenCharge.Domain.Reservations;

/// <summary>Pure reservation rules: input validation, collision check and the next free start for a 409 response.</summary>
public static class ReservationRules
{
    public const int MinHours = 1;
    public const int MaxHours = 6;

    /// <summary>Reservations start on a half-hour boundary, the same grid as the energy mix intervals.</summary>
    public static readonly TimeSpan Slot = HalfHourInterval.Length;

    /// <summary>
    /// Returns every rule the reservation breaks (empty list = valid). All rules are checked,
    /// so the client can show all problems at once.
    /// </summary>
    public static IReadOnlyList<ReservationError> Validate(DateTimeOffset start, int durationHours, DateTimeOffset now)
    {
        List<ReservationError> errors = [];

        if (start < now)
        {
            errors.Add(new ReservationError(ErrorCodes.StartInPast, "Reservation cannot start in the past."));
        }

        if (!IsAligned(start))
        {
            errors.Add(new ReservationError(
                ErrorCodes.StartNotAligned,
                "Reservation must start on a full hour or half hour."));
        }

        if (durationHours is < MinHours or > MaxHours)
        {
            errors.Add(new ReservationError(
                ErrorCodes.InvalidDuration,
                $"Reservation must last between {MinHours} and {MaxHours} hours."));
        }

        return errors;
    }

    /// <summary>Whether the instant lies on the :00/:30 grid. UK offsets are whole hours, so UTC and UK alignment are equal.</summary>
    public static bool IsAligned(DateTimeOffset instant) => instant.UtcTicks % Slot.Ticks == 0;

    /// <summary>Whether two half-open ranges <c>[start, end)</c> collide; 10:00–12:00 and 12:00–14:00 do not.</summary>
    public static bool Overlaps(TimeRange a, TimeRange b) => a.Overlaps(b);

    /// <summary>
    /// The earliest start at or after <paramref name="requested"/>.Start at which a reservation of the same length
    /// collides with none of the <paramref name="busy"/> ranges. Returns the requested start when it is already free.
    /// </summary>
    public static DateTimeOffset NextFreeStart(TimeRange requested, IEnumerable<TimeRange> busy)
    {
        ArgumentNullException.ThrowIfNull(busy);

        TimeSpan duration = requested.Duration;
        DateTimeOffset candidate = requested.Start;

        // Sorted by start, a single pass suffices: the candidate only moves forward, and once a busy range
        // starts after the candidate ends, so do all the following ones.
        foreach (TimeRange range in busy.OrderBy(r => r.Start))
        {
            TimeRange slot = TimeRange.FromDuration(candidate, duration);

            if (range.Start >= slot.End)
            {
                break;
            }

            if (range.Overlaps(slot))
            {
                candidate = range.End;
            }
        }

        return candidate;
    }
}
