using GreenCharge.Domain.Energy;
using GreenCharge.Domain.Tests.Support;
using GreenCharge.Domain.Time;

using Microsoft.Extensions.Time.Testing;

using Shouldly;

using static GreenCharge.Domain.Tests.Support.IntervalFactory;

namespace GreenCharge.Domain.Tests.Energy;

public class EnergyMixCalculatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    [Fact]
    public void Returns_three_consecutive_days_starting_today()
    {
        IReadOnlyList<DailyMix> days = EnergyMixCalculator.Calculate([], Today);

        days.Select(d => d.Date).ShouldBe([Today, Today.AddDays(1), Today.AddDays(2)]);
    }

    [Fact]
    public void Full_day_has_48_intervals_and_is_complete()
    {
        List<HalfHourInterval> intervals = FullDay(Today, 40);

        DailyMix day = EnergyMixCalculator.Calculate(intervals, Today)[0];

        day.IntervalCount.ShouldBe(48);
        day.ExpectedIntervalCount.ShouldBe(48);
        day.IsComplete.ShouldBeTrue();
        day.CleanShare.ShouldBe(40, tolerance: 1e-9);
    }

    [Fact]
    public void Averages_each_fuel_over_intervals_of_the_day()
    {
        DateTimeOffset start = UkTime.StartOfDayUtc(Today);
        List<HalfHourInterval> intervals = Sequence(start, 20, 40, 60);

        DailyMix day = EnergyMixCalculator.Calculate(intervals, Today)[0];

        day.Fuels[FuelType.Wind].ShouldBe(40, tolerance: 1e-9);
        day.Fuels[FuelType.Gas].ShouldBe(60, tolerance: 1e-9);
        day.Fuels[FuelType.Coal].ShouldBe(0);
        day.Fuels.Keys.ShouldBe(FuelTypes.All, ignoreOrder: true);
    }

    [Fact]
    public void Partial_day_is_marked_incomplete_with_real_count()
    {
        List<HalfHourInterval> intervals = FullDay(Today.AddDays(2), 50).Take(34).ToList();

        DailyMix day = EnergyMixCalculator.Calculate(intervals, Today)[2];

        day.IntervalCount.ShouldBe(34);
        day.ExpectedIntervalCount.ShouldBe(48);
        day.IsComplete.ShouldBeFalse();
        day.CleanShare.ShouldBe(50, tolerance: 1e-9);
    }

    [Fact]
    public void Day_without_data_has_zero_count_and_zero_shares()
    {
        DailyMix day = EnergyMixCalculator.Calculate(FullDay(Today, 40), Today)[1];

        day.IntervalCount.ShouldBe(0);
        day.IsComplete.ShouldBeFalse();
        day.CleanShare.ShouldBe(0);
        day.IsCleanest.ShouldBeFalse();
    }

    [Theory]
    [InlineData(2026, 3, 29, 46)]
    [InlineData(2026, 10, 25, 50)]
    public void Dst_change_day_expects_46_or_50_intervals(int year, int month, int day, int expected)
    {
        DateOnly date = new(year, month, day);
        List<HalfHourInterval> intervals = FullDay(date, 30);

        DailyMix mix = EnergyMixCalculator.Calculate(intervals, date)[0];

        mix.IntervalCount.ShouldBe(expected);
        mix.ExpectedIntervalCount.ShouldBe(expected);
        mix.IsComplete.ShouldBeTrue();
    }

    [Fact]
    public void Clean_share_is_sum_of_averaged_clean_fuels()
    {
        Dictionary<FuelType, double> mix = new()
        {
            [FuelType.Biomass] = 5,
            [FuelType.Nuclear] = 10,
            [FuelType.Hydro] = 2,
            [FuelType.Wind] = 20,
            [FuelType.Solar] = 3,
            [FuelType.Gas] = 50,
            [FuelType.Coal] = 1,
            [FuelType.Imports] = 7,
            [FuelType.Other] = 2,
        };
        HalfHourInterval interval = new(UkTime.StartOfDayUtc(Today), mix);

        DailyMix day = EnergyMixCalculator.Calculate([interval], Today)[0];

        day.CleanShare.ShouldBe(5 + 10 + 2 + 20 + 3, tolerance: 1e-9);
    }

    [Fact]
    public void Exactly_one_cleanest_day_is_marked()
    {
        List<HalfHourInterval> intervals =
        [
            .. FullDay(Today, 30),
            .. FullDay(Today.AddDays(1), 70),
            .. FullDay(Today.AddDays(2), 50),
        ];

        IReadOnlyList<DailyMix> days = EnergyMixCalculator.Calculate(intervals, Today);

        days.Select(d => d.IsCleanest).ShouldBe([false, true, false]);
    }

    [Fact]
    public void Cleanest_tie_goes_to_earlier_day()
    {
        List<HalfHourInterval> intervals =
        [
            .. FullDay(Today, 60),
            .. FullDay(Today.AddDays(1), 60),
        ];

        IReadOnlyList<DailyMix> days = EnergyMixCalculator.Calculate(intervals, Today);

        days.Select(d => d.IsCleanest).ShouldBe([true, false, false]);
    }

    [Fact]
    public void Interval_from_previous_day_23_30_is_ignored()
    {
        List<HalfHourInterval> intervals =
        [
            Interval(Utc(2026, 12, 4, 23, 30), 100),
            .. FullDay(Today, 20),
        ];

        DailyMix day = EnergyMixCalculator.Calculate(intervals, Today)[0];

        day.IntervalCount.ShouldBe(48);
        day.CleanShare.ShouldBe(20, tolerance: 1e-9);
    }

    [Fact]
    public void Intervals_after_the_third_day_are_ignored()
    {
        List<HalfHourInterval> intervals = FullDay(Today.AddDays(3), 90);

        IReadOnlyList<DailyMix> days = EnergyMixCalculator.Calculate(intervals, Today);

        days.ShouldAllBe(d => d.IntervalCount == 0);
    }

    [Fact]
    public void Real_fixture_from_5_december_2026()
    {
        FakeTimeProvider time = new(GenerationFixture.RecordedAt);
        IReadOnlyList<HalfHourInterval> intervals = GenerationFixture.Load();

        IReadOnlyList<DailyMix> days = EnergyMixCalculator.Calculate(intervals, UkTime.Today(time));

        days.Select(d => d.Date).ShouldBe(
            [new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 7)]);
        days.ShouldAllBe(d => Math.Abs(d.Fuels.Values.Sum() - 100) < 0.5);

        days[0].IntervalCount.ShouldBe(48);
        days[0].IsComplete.ShouldBeTrue();
        days[1].IntervalCount.ShouldBe(48);
        days[1].IsComplete.ShouldBeTrue();
        days[2].IntervalCount.ShouldBe(34);
        days[2].IsComplete.ShouldBeFalse();

        // 1 (Dec 4 23:30Z) + 48 + 48 + 34 = 131 – the previous-day interval is not assigned to any day.
        intervals.Count.ShouldBe(131);
        days.Sum(d => d.IntervalCount).ShouldBe(130);
        days.Count(d => d.IsCleanest).ShouldBe(1);
    }
}
