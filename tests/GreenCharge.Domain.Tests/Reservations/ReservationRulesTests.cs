using GreenCharge.Domain.Reservations;

using Shouldly;

using static GreenCharge.Domain.Tests.Support.IntervalFactory;

namespace GreenCharge.Domain.Tests.Reservations;

public class ReservationRulesTests
{
    private static readonly DateTimeOffset Now = Utc(2026, 12, 5, 10, 7);

    private static TimeRange Range(int startHour, int startMinute, int endHour, int endMinute) =>
        new(Utc(2026, 12, 6, startHour, startMinute), Utc(2026, 12, 6, endHour, endMinute));

    // ---- Validate ----

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public void Valid_reservation_has_no_errors(int hours)
    {
        ReservationRules.Validate(Utc(2026, 12, 6, 3), hours, Now).ShouldBeEmpty();
    }

    [Fact]
    public void Start_in_the_past_is_rejected()
    {
        IReadOnlyList<ReservationError> errors = ReservationRules.Validate(Utc(2026, 12, 5, 9, 30), 2, Now);

        errors.Select(e => e.Code).ShouldBe([ErrorCodes.StartInPast]);
    }

    [Fact]
    public void Start_exactly_now_is_not_in_the_past()
    {
        DateTimeOffset now = Utc(2026, 12, 5, 10, 30);

        ReservationRules.Validate(now, 1, now).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(15, 0)]
    [InlineData(0, 1)]
    [InlineData(45, 0)]
    public void Start_off_the_half_hour_grid_is_rejected(int minute, int second)
    {
        DateTimeOffset start = Utc(2026, 12, 6, 3).AddMinutes(minute).AddSeconds(second);

        IReadOnlyList<ReservationError> errors = ReservationRules.Validate(start, 2, Now);

        errors.Select(e => e.Code).ShouldBe([ErrorCodes.StartNotAligned]);
    }

    [Fact]
    public void Half_hour_start_in_uk_summer_time_is_aligned()
    {
        // 2026-07-02 03:30 BST = 02:30 UTC.
        DateTimeOffset start = new(2026, 7, 2, 3, 30, 0, TimeSpan.FromHours(1));

        ReservationRules.Validate(start, 1, Utc(2026, 7, 1, 12)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-2)]
    public void Duration_outside_1_to_6_hours_is_rejected(int hours)
    {
        IReadOnlyList<ReservationError> errors = ReservationRules.Validate(Utc(2026, 12, 6, 3), hours, Now);

        errors.Select(e => e.Code).ShouldBe([ErrorCodes.InvalidDuration]);
    }

    [Fact]
    public void All_violations_are_reported_together()
    {
        IReadOnlyList<ReservationError> errors = ReservationRules.Validate(Utc(2026, 12, 5, 8, 10), 0, Now);

        errors.Select(e => e.Code).ShouldBe(
            [ErrorCodes.StartInPast, ErrorCodes.StartNotAligned, ErrorCodes.InvalidDuration],
            ignoreOrder: true);
        errors.ShouldAllBe(e => !string.IsNullOrWhiteSpace(e.Message));
    }

    // ---- Overlaps ----

    [Fact]
    public void Adjacent_ranges_do_not_overlap()
    {
        TimeRange morning = Range(10, 0, 12, 0);
        TimeRange noon = Range(12, 0, 14, 0);

        ReservationRules.Overlaps(morning, noon).ShouldBeFalse();
        ReservationRules.Overlaps(noon, morning).ShouldBeFalse();
    }

    [Theory]
    [InlineData(11, 0, 13, 0)] // partial overlap at the end
    [InlineData(9, 0, 10, 30)] // partial overlap at the start
    [InlineData(10, 30, 11, 30)] // contained
    [InlineData(9, 0, 13, 0)] // containing
    [InlineData(10, 0, 12, 0)] // identical
    public void Intersecting_ranges_overlap(int startHour, int startMinute, int endHour, int endMinute)
    {
        TimeRange existing = Range(10, 0, 12, 0);
        TimeRange other = Range(startHour, startMinute, endHour, endMinute);

        ReservationRules.Overlaps(existing, other).ShouldBeTrue();
        ReservationRules.Overlaps(other, existing).ShouldBeTrue();
    }

    [Fact]
    public void Disjoint_ranges_do_not_overlap()
    {
        ReservationRules.Overlaps(Range(8, 0, 9, 0), Range(10, 0, 11, 0)).ShouldBeFalse();
    }

    [Fact]
    public void Range_must_end_after_it_starts()
    {
        Should.Throw<ArgumentException>(() => Range(10, 0, 10, 0));
        Should.Throw<ArgumentException>(() => Range(10, 0, 9, 0));
    }

    // ---- NextFreeStart ----

    [Fact]
    public void Free_requested_start_is_returned_unchanged()
    {
        TimeRange requested = Range(12, 0, 14, 0);

        ReservationRules.NextFreeStart(requested, [Range(10, 0, 12, 0), Range(14, 0, 15, 0)])
            .ShouldBe(requested.Start);
    }

    [Fact]
    public void No_busy_ranges_returns_requested_start()
    {
        TimeRange requested = Range(12, 0, 14, 0);

        ReservationRules.NextFreeStart(requested, []).ShouldBe(requested.Start);
    }

    [Fact]
    public void Collision_moves_start_to_end_of_busy_range()
    {
        // Busy 03:00–05:00, requested 04:00–06:00 → "book from 05:00".
        DateTimeOffset next = ReservationRules.NextFreeStart(Range(4, 0, 6, 0), [Range(3, 0, 5, 0)]);

        next.ShouldBe(Utc(2026, 12, 6, 5));
    }

    [Fact]
    public void Gap_too_short_for_the_duration_is_skipped()
    {
        // 1 h gap between 12:00 and 13:00 is too short for 2 h; the next fit starts at 14:00.
        TimeRange[] busy = [Range(10, 0, 12, 0), Range(13, 0, 14, 0)];

        ReservationRules.NextFreeStart(Range(10, 0, 12, 0), busy).ShouldBe(Utc(2026, 12, 6, 14));
    }

    [Fact]
    public void Gap_exactly_as_long_as_the_duration_is_used()
    {
        TimeRange[] busy = [Range(10, 0, 12, 0), Range(14, 0, 16, 0)];

        ReservationRules.NextFreeStart(Range(11, 0, 13, 0), busy).ShouldBe(Utc(2026, 12, 6, 12));
    }

    [Fact]
    public void Busy_ranges_may_be_unordered_and_nested()
    {
        TimeRange[] busy = [Range(13, 30, 14, 30), Range(10, 30, 11, 0), Range(10, 0, 12, 30)];

        ReservationRules.NextFreeStart(Range(10, 0, 11, 0), busy).ShouldBe(Utc(2026, 12, 6, 12, 30));
    }

    [Fact]
    public void Busy_ranges_before_the_request_are_ignored()
    {
        TimeRange[] busy = [Range(6, 0, 8, 0), Range(9, 0, 10, 0)];

        ReservationRules.NextFreeStart(Range(9, 30, 10, 30), busy).ShouldBe(Utc(2026, 12, 6, 10));
    }

    [Fact]
    public void Next_free_slot_can_cross_midnight()
    {
        TimeRange requested = new(Utc(2026, 12, 6, 22), Utc(2026, 12, 7, 1));
        TimeRange busy = new(Utc(2026, 12, 6, 21), Utc(2026, 12, 7, 0, 30));

        DateTimeOffset next = ReservationRules.NextFreeStart(requested, [busy]);

        next.ShouldBe(Utc(2026, 12, 7, 0, 30));
        ReservationRules.Overlaps(TimeRange.FromDuration(next, requested.Duration), busy).ShouldBeFalse();
    }
}
