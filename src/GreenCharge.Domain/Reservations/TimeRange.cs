namespace GreenCharge.Domain.Reservations;

/// <summary>Half-open time range <c>[Start, End)</c>: the end instant is not part of the range.</summary>
public readonly record struct TimeRange
{
    public TimeRange(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start)
        {
            throw new ArgumentException("End must be after start.", nameof(end));
        }

        Start = start;
        End = end;
    }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public TimeSpan Duration => End - Start;

    public static TimeRange FromDuration(DateTimeOffset start, TimeSpan duration) => new(start, start + duration);

    /// <summary>Two half-open ranges overlap when each starts before the other ends; touching ranges do not overlap.</summary>
    public bool Overlaps(TimeRange other) => Start < other.End && other.Start < End;
}
