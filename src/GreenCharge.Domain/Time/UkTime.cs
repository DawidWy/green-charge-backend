namespace GreenCharge.Domain.Time;

/// <summary>Przeliczenia między dobą w strefie Europe/London a zakresem UTC.</summary>
public static class UkTime
{
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    /// <summary>Data w Wielkiej Brytanii dla podanej chwili.</summary>
    public static DateOnly ToUkDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    /// <summary>Bieżąca data w Wielkiej Brytanii.</summary>
    public static DateOnly Today(TimeProvider timeProvider) => ToUkDate(timeProvider.GetUtcNow());

    /// <summary>Początek doby UK (00:00 czasu lokalnego) w UTC.</summary>
    public static DateTimeOffset StartOfDayUtc(DateOnly ukDate)
    {
        // Zmiana czasu w UK następuje o 01:00/02:00, więc północ nigdy nie jest niejednoznaczna ani pominięta.
        DateTime localMidnight = ukDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localMidnight, Zone), TimeSpan.Zero);
    }

    /// <summary>
    /// Zakres UTC <c>[StartUtc, EndUtc)</c> doby UK. Zwykle 24 h, w dniu zmiany czasu 23 h (marzec) lub 25 h (październik).
    /// </summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) DayRangeUtc(DateOnly ukDate) =>
        (StartOfDayUtc(ukDate), StartOfDayUtc(ukDate.AddDays(1)));
}
