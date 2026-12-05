using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

using GreenCharge.Domain.Energy;
using GreenCharge.Domain.Time;

using Polly;

namespace GreenCharge.Infrastructure.CarbonIntensity;

/// <summary>Typed HttpClient for the Carbon Intensity API (resilience is configured in DI).</summary>
public sealed class CarbonIntensityClient(HttpClient httpClient)
{
    private const string UrlDateFormat = "yyyy-MM-dd'T'HH:mm'Z'";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Half-hour generation mix from <paramref name="today"/> 00:00 to the day after tomorrow 24:00 (UK time).
    /// The API prepends the interval that <em>ends</em> at the requested start (e.g. 23:30–00:00 of yesterday);
    /// it is dropped here, so callers only ever see intervals starting today or later.
    /// </summary>
    /// <exception cref="CarbonApiUnavailableException">The API failed, timed out, or returned malformed data.</exception>
    public async Task<IReadOnlyList<HalfHourInterval>> GetGenerationAsync(DateOnly today, CancellationToken cancellationToken)
    {
        DateTimeOffset from = UkTime.StartOfDayUtc(today);
        DateTimeOffset to = UkTime.StartOfDayUtc(today.AddDays(3));
        string url = $"generation/{Format(from)}/{Format(to)}";

        try
        {
            GenerationResponse? response = await httpClient.GetFromJsonAsync<GenerationResponse>(
                url, JsonOptions, cancellationToken);

            return (response?.Data ?? [])
                .Select(ToInterval)
                .Where(i => i.StartUtc >= from && i.StartUtc < to)
                .DistinctBy(i => i.StartUtc)
                .OrderBy(i => i.StartUtc)
                .ToList();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException
                                       or TaskCanceledException
                                       or ExecutionRejectedException
                                       or JsonException
                                       or FormatException
                                       or ArgumentException)
        {
            throw new CarbonApiUnavailableException("Carbon Intensity API is unavailable.", ex);
        }
    }

    private static string Format(DateTimeOffset utc) => utc.UtcDateTime.ToString(UrlDateFormat, CultureInfo.InvariantCulture);

    private static HalfHourInterval ToInterval(GenerationItem item)
    {
        if (string.IsNullOrEmpty(item.From))
        {
            throw new FormatException("Interval without 'from'.");
        }

        DateTimeOffset start = DateTimeOffset.Parse(
            item.From,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        Dictionary<FuelType, double> mix = [];
        foreach (GenerationMixItem fuel in item.GenerationMix ?? [])
        {
            // Unknown fuels (if the API ever adds one) are ignored rather than failing the whole response.
            if (FuelTypes.TryParse(fuel.Fuel, out FuelType type))
            {
                mix[type] = fuel.Perc;
            }
        }

        return new HalfHourInterval(start, mix);
    }
}
