using System.Globalization;
using System.Text.Json;

using GreenCharge.Domain.Energy;

namespace GreenCharge.Domain.Tests.Support;

/// <summary>Loads the real Carbon Intensity API response recorded in step 1 (2026-12-05).</summary>
internal static class GenerationFixture
{
    public static readonly DateTimeOffset RecordedAt = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<HalfHourInterval> Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "generation-3days.json");
        using FileStream stream = File.OpenRead(path);
        using JsonDocument document = JsonDocument.Parse(stream);

        return document.RootElement.GetProperty("data")
            .EnumerateArray()
            .Select(ToInterval)
            .ToList();
    }

    private static HalfHourInterval ToInterval(JsonElement item)
    {
        DateTimeOffset start = DateTimeOffset.Parse(
            item.GetProperty("from").GetString()!,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        Dictionary<FuelType, double> mix = [];
        foreach (JsonElement fuel in item.GetProperty("generationmix").EnumerateArray())
        {
            if (FuelTypes.TryParse(fuel.GetProperty("fuel").GetString(), out FuelType type))
            {
                mix[type] = fuel.GetProperty("perc").GetDouble();
            }
        }

        return new HalfHourInterval(start, mix);
    }
}
