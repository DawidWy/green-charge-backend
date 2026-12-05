namespace GreenCharge.Domain.Time;

/// <summary>Conversions between a Europe/London day and a UTC range.</summary>
public static class UkTime
{
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    /// <summary>UK date for the given instant.</summary>
    public static DateOnly ToUkDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    /// <summary>Current UK date.</summary>
    public static DateOnly Today(TimeProvider timeProvider) => ToUkDate(timeProvider.GetUtcNow());

    /// <summary>Start of the UK day (00:00 local time) in UTC.</summary>
    public static DateTimeOffset StartOfDayUtc(DateOnly ukDate)
    {
        // UK clocks change at 01:00/02:00, so midnight is never ambiguous or skipped.
        DateTime localMidnight = ukDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localMidnight, Zone), TimeSpan.Zero);
    }

    /// <summary>
    /// UTC range <c>[StartUtc, EndUtc)</c> of a UK day. Usually 24 h; 23 h (March) or 25 h (October) on clock-change days.
    /// </summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) DayRangeUtc(DateOnly ukDate) =>
        (StartOfDayUtc(ukDate), StartOfDayUtc(ukDate.AddDays(1)));
}
