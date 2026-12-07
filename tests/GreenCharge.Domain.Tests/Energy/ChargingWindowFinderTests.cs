using GreenCharge.Domain.Energy;
using GreenCharge.Domain.Reservations;
using GreenCharge.Domain.Tests.Support;

using Microsoft.Extensions.Time.Testing;

using Shouldly;

using static GreenCharge.Domain.Tests.Support.IntervalFactory;

namespace GreenCharge.Domain.Tests.Energy;

public class ChargingWindowFinderTests
{
    // Now = 2026-12-05 10:00 UTC (winter, UK time = UTC). Tomorrow = Dec 6, day after tomorrow = Dec 7.
    private static readonly DateTimeOffset Now = Utc(2026, 12, 5, 10);
    private static readonly DateTimeOffset Tomorrow = Utc(2026, 12, 6);
    private static readonly DateTimeOffset DayAfterTomorrow = Utc(2026, 12, 7);

    private static ChargingWindowFinder CreateFinder(DateTimeOffset? now = null) =>
        new(new FakeTimeProvider(now ?? Now));

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 6)]
    [InlineData(6, 12)]
    public void Window_spans_two_intervals_per_hour(int hours, int expectedIntervals)
    {
        List<HalfHourInterval> intervals = Sequence(Tomorrow, Enumerable.Repeat(50.0, 20).ToArray());

        ChargingWindow? window = CreateFinder().Find(intervals, hours);

        window.ShouldNotBeNull();
        (window.EndUtc - window.StartUtc).ShouldBe(TimeSpan.FromHours(hours));
        window.IntervalCount.ShouldBe(expectedIntervals);
    }

    [Fact]
    public void Picks_window_with_highest_average_clean_share()
    {
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 10, 20, 80, 90, 30, 85, 95);

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddMinutes(150));
        window.CleanShare.ShouldBe(90, tolerance: 1e-9);
    }

    [Fact]
    public void Window_can_cross_midnight_between_tomorrow_and_day_after()
    {
        List<HalfHourInterval> intervals =
        [
            .. Sequence(DayAfterTomorrow.AddHours(-2), 10, 10, 10, 90),
            .. Sequence(DayAfterTomorrow, 90, 10, 10, 10),
        ];

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Utc(2026, 12, 6, 23, 30));
        window.EndUtc.ShouldBe(Utc(2026, 12, 7, 0, 30));
        window.CleanShare.ShouldBe(90, tolerance: 1e-9);
    }

    [Fact]
    public void Intervals_from_today_are_skipped()
    {
        List<HalfHourInterval> intervals =
        [
            .. Sequence(Utc(2026, 12, 5, 22), 100, 100, 100, 100),
            .. Sequence(Tomorrow, 40, 40, 60, 60),
        ];

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddHours(1));
        window.CleanShare.ShouldBe(60, tolerance: 1e-9);
    }

    [Fact]
    public void Intervals_after_day_after_tomorrow_are_skipped()
    {
        List<HalfHourInterval> intervals =
        [
            .. Sequence(DayAfterTomorrow.AddHours(23), 40, 40),
            .. Sequence(Utc(2026, 12, 8), 100, 100),
        ];

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.EndUtc.ShouldBe(Utc(2026, 12, 8));
    }

    [Fact]
    public void Best_window_at_start_of_data()
    {
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 90, 90, 10, 10, 10, 10);

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow);
    }

    [Fact]
    public void Best_window_at_end_of_data_never_exceeds_last_interval()
    {
        // The forecast ends at Dec 7 17:00Z, as in the step 1 fixture.
        DateTimeOffset lastStart = Utc(2026, 12, 7, 16, 30);
        List<HalfHourInterval> intervals =
        [
            .. Sequence(lastStart.AddHours(-2), 10, 10, 10, 10),
            .. Sequence(lastStart, 95),
        ];
        intervals[^2] = Interval(intervals[^2].StartUtc, 95);

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(lastStart.AddMinutes(-30));
        window.EndUtc.ShouldBe(Utc(2026, 12, 7, 17));
    }

    [Fact]
    public void Tie_resolves_to_earlier_window()
    {
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 10, 70, 70, 10, 70, 70, 10);

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddMinutes(30));
    }

    [Fact]
    public void Tie_with_floating_point_noise_still_resolves_to_earlier_window()
    {
        // The rolling sum accumulates rounding errors – equal windows must not "win" due to noise.
        double[] shares = [33.3, 33.4, 12.1, 0.7, 14.9, 33.3, 33.4, 2.2, 7.3, 33.3, 33.4];

        ChargingWindow? window = CreateFinder().Find(Sequence(Tomorrow, shares), 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow);
    }

    [Fact]
    public void Window_does_not_span_a_gap_in_data()
    {
        // Missing 01:00–01:30 interval: the 00:30–01:30 window doesn't exist, even though both neighbours are the best.
        List<HalfHourInterval> intervals =
        [
            .. Sequence(Tomorrow, 20, 90),
            .. Sequence(Tomorrow.AddMinutes(90), 90, 30, 40, 40),
        ];

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddMinutes(90));
        window.CleanShare.ShouldBe(60, tolerance: 1e-9);
    }

    [Fact]
    public void Returns_null_when_no_contiguous_run_is_long_enough()
    {
        List<HalfHourInterval> intervals =
        [
            .. Sequence(Tomorrow, 50, 50, 50),
            .. Sequence(Tomorrow.AddHours(3), 50, 50, 50),
        ];

        CreateFinder().Find(intervals, 2).ShouldBeNull();
    }

    [Fact]
    public void Unordered_input_is_handled()
    {
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 10, 20, 80, 90, 30);
        intervals.Reverse();

        ChargingWindow? window = CreateFinder().Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddHours(1));
    }

    [Fact]
    public void Range_follows_uk_days_in_summer()
    {
        // 2026-07-01 12:00 UTC = 13:00 BST. UK tomorrow (Jul 2) starts at Jul 1 23:00Z.
        DateTimeOffset now = Utc(2026, 7, 1, 12);
        // Intervals at 22:00Z and 22:30Z are still "today" (23:00–00:00 BST) and must be skipped.
        List<HalfHourInterval> intervals = Sequence(Utc(2026, 7, 1, 22), 100, 100, 40, 60);

        ChargingWindow? window = CreateFinder(now).Find(intervals, 1);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Utc(2026, 7, 1, 23));
        window.CleanShare.ShouldBe(50, tolerance: 1e-9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-1)]
    public void Hours_outside_1_to_6_are_rejected(int hours)
    {
        DomainException ex = Should.Throw<DomainException>(() => CreateFinder().Find([], hours));

        ex.Code.ShouldBe(ChargingWindowFinder.InvalidDurationCode);
    }

    [Fact]
    public void Busy_ranges_are_skipped()
    {
        // The best hour (Tomorrow 01:00–02:00) is reserved, so the next best free one wins.
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 10, 10, 95, 95, 10, 80, 80, 10);
        TimeRange[] busy = [new(Tomorrow.AddHours(1), Tomorrow.AddHours(2))];

        ChargingWindow? window = CreateFinder().Find(intervals, 1, busy);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddMinutes(150));
        window.CleanShare.ShouldBe(80, tolerance: 1e-9);
    }

    [Fact]
    public void Window_never_spans_a_busy_range()
    {
        // 2.5 h of 90% split by a 30-minute reservation: the 2-hour window has to start after it.
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 90, 90, 90, 90, 90, 20, 20, 20, 20);
        TimeRange[] busy = [new(Tomorrow.AddHours(1), Tomorrow.AddMinutes(90))];

        ChargingWindow? window = CreateFinder().Find(intervals, 2, busy);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddMinutes(90));
        window.EndUtc.ShouldBe(Tomorrow.AddMinutes(210));
    }

    [Fact]
    public void Touching_busy_range_does_not_block_window()
    {
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 10, 10, 90, 90);
        TimeRange[] busy = [new(Tomorrow, Tomorrow.AddHours(1))];

        ChargingWindow? window = CreateFinder().Find(intervals, 1, busy);

        window.ShouldNotBeNull();
        window.StartUtc.ShouldBe(Tomorrow.AddHours(1));
    }

    [Fact]
    public void Returns_null_when_busy_ranges_leave_no_room()
    {
        List<HalfHourInterval> intervals = Sequence(Tomorrow, 50, 50, 50, 50);
        TimeRange[] busy = [new(Tomorrow.AddMinutes(30), Tomorrow.AddMinutes(60))];

        CreateFinder().Find(intervals, 1, busy).ShouldNotBeNull();
        CreateFinder().Find(intervals, 2, busy).ShouldBeNull();
    }

    [Fact]
    public void Real_fixture_from_5_december_2026()
    {
        IReadOnlyList<HalfHourInterval> intervals = GenerationFixture.Load();
        ChargingWindowFinder finder = new(new FakeTimeProvider(GenerationFixture.RecordedAt));

        for (int hours = ChargingWindowFinder.MinHours; hours <= ChargingWindowFinder.MaxHours; hours++)
        {
            ChargingWindow? window = finder.Find(intervals, hours);

            window.ShouldNotBeNull();
            window.StartUtc.ShouldBeGreaterThanOrEqualTo(Tomorrow);
            window.EndUtc.ShouldBeLessThanOrEqualTo(Utc(2026, 12, 7, 17));
            window.IntervalCount.ShouldBe(hours * 2);
            window.CleanShare.ShouldBeInRange(0, 100);

            double expected = intervals
                .Where(i => i.StartUtc >= window.StartUtc && i.StartUtc < window.EndUtc)
                .Average(i => i.CleanShare);
            window.CleanShare.ShouldBe(expected, tolerance: 1e-9);
        }
    }
}
