using GreenCharge.Domain.Energy;

using Shouldly;

namespace GreenCharge.Domain.Tests.Energy;

public class HalfHourIntervalTests
{
    private static readonly Dictionary<FuelType, double> SampleMix = new()
    {
        [FuelType.Biomass] = 8.9,
        [FuelType.Coal] = 0,
        [FuelType.Imports] = 0.5,
        [FuelType.Gas] = 49.7,
        [FuelType.Nuclear] = 11.3,
        [FuelType.Other] = 1.9,
        [FuelType.Hydro] = 0.8,
        [FuelType.Solar] = 0,
        [FuelType.Wind] = 26.9,
    };

    [Fact]
    public void There_are_nine_fuels_and_five_clean_ones()
    {
        FuelTypes.All.Count.ShouldBe(9);
        FuelTypes.Clean.ShouldBe(
            [FuelType.Biomass, FuelType.Nuclear, FuelType.Hydro, FuelType.Wind, FuelType.Solar],
            ignoreOrder: true);
    }

    [Fact]
    public void CleanShare_sums_clean_fuels()
    {
        HalfHourInterval interval = new(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero), SampleMix);

        interval.CleanShare.ShouldBe(8.9 + 11.3 + 0.8 + 0 + 26.9, tolerance: 1e-9);
    }

    [Fact]
    public void Interval_23_30_to_midnight_belongs_to_previous_day()
    {
        HalfHourInterval interval = new(new DateTimeOffset(2026, 12, 4, 23, 30, 0, TimeSpan.Zero), SampleMix);

        interval.UkDate.ShouldBe(new DateOnly(2026, 12, 4));
        interval.EndUtc.ShouldBe(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Interval_23_00_utc_in_summer_belongs_to_next_uk_day()
    {
        HalfHourInterval interval = new(new DateTimeOffset(2026, 6, 30, 23, 0, 0, TimeSpan.Zero), SampleMix);

        interval.UkDate.ShouldBe(new DateOnly(2026, 7, 1));
    }

    [Fact]
    public void Rejects_non_utc_or_unaligned_start()
    {
        Should.Throw<ArgumentException>(() =>
            new HalfHourInterval(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.FromHours(1)), SampleMix));
        Should.Throw<ArgumentException>(() =>
            new HalfHourInterval(new DateTimeOffset(2026, 12, 5, 0, 15, 0, TimeSpan.Zero), SampleMix));
    }

    [Theory]
    [InlineData("biomass", FuelType.Biomass)]
    [InlineData("wind", FuelType.Wind)]
    public void Parses_api_fuel_names(string name, FuelType expected)
    {
        FuelTypes.TryParse(name, out FuelType fuel).ShouldBeTrue();
        fuel.ShouldBe(expected);
        fuel.ToApiName().ShouldBe(name);
    }

    [Fact]
    public void Unknown_fuel_name_is_rejected()
    {
        FuelTypes.TryParse("unicorn", out _).ShouldBeFalse();
    }
}
