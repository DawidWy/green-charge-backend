using GreenCharge.Domain.Time;

using Shouldly;

namespace GreenCharge.Domain.Tests.Time;

public class UkTimeTests
{
    [Fact]
    public void Winter_day_is_24h_and_aligned_with_utc()
    {
        (DateTimeOffset start, DateTimeOffset end) = UkTime.DayRangeUtc(new DateOnly(2026, 12, 5));

        start.ShouldBe(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
        end.ShouldBe(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Summer_day_starts_at_23_utc_previous_day()
    {
        (DateTimeOffset start, DateTimeOffset end) = UkTime.DayRangeUtc(new DateOnly(2026, 7, 1));

        start.ShouldBe(new DateTimeOffset(2026, 6, 30, 23, 0, 0, TimeSpan.Zero));
        end.ShouldBe(new DateTimeOffset(2026, 7, 1, 23, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(2026, 3, 29, 23)]
    [InlineData(2026, 10, 25, 25)]
    public void Dst_change_days_have_23_or_25_hours(int year, int month, int day, int expectedHours)
    {
        (DateTimeOffset start, DateTimeOffset end) = UkTime.DayRangeUtc(new DateOnly(year, month, day));

        (end - start).ShouldBe(TimeSpan.FromHours(expectedHours));
    }

    [Fact]
    public void ToUkDate_uses_local_date_in_summer()
    {
        UkTime.ToUkDate(new DateTimeOffset(2026, 6, 30, 23, 30, 0, TimeSpan.Zero))
            .ShouldBe(new DateOnly(2026, 7, 1));
    }
}
