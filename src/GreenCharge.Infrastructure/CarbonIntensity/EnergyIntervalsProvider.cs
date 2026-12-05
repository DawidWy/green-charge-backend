using GreenCharge.Domain.Energy;
using GreenCharge.Domain.Time;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GreenCharge.Infrastructure.CarbonIntensity;

/// <summary>Intervals from today 00:00 UK time onwards, with the moment they were fetched.</summary>
/// <param name="IsStale">The API just failed and these are older cached data (at most 2 h by default).</param>
public sealed record IntervalsSnapshot(
    IReadOnlyList<HalfHourInterval> Intervals,
    DateOnly UkDate,
    DateTimeOffset FetchedAt,
    bool IsStale);

/// <summary>
/// Caches Carbon Intensity data in <see cref="IMemoryCache"/>: fresh for 15 min, and when the API fails,
/// data up to 2 h old is served with <see cref="IntervalsSnapshot.IsStale"/> set. Otherwise
/// <see cref="CarbonApiUnavailableException"/> is thrown. Ages are measured with <see cref="TimeProvider"/>.
/// </summary>
public sealed class EnergyIntervalsProvider(
    CarbonIntensityClient client,
    IMemoryCache cache,
    TimeProvider timeProvider,
    IOptions<CarbonIntensityOptions> options,
    ILogger<EnergyIntervalsProvider> logger)
{
    private const string CacheKey = "carbon-intensity:generation";

    public async Task<IntervalsSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        CarbonIntensityOptions settings = options.Value;
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateOnly today = UkTime.Today(timeProvider);

        cache.TryGetValue(CacheKey, out IntervalsSnapshot? cached);

        // After UK midnight the cached range starts a day too early, so it is refreshed even if recent.
        if (cached is not null && cached.UkDate == today && now - cached.FetchedAt < settings.FreshFor)
        {
            return cached;
        }

        try
        {
            IReadOnlyList<HalfHourInterval> intervals = await client.GetGenerationAsync(today, cancellationToken);
            IntervalsSnapshot fresh = new(intervals, today, now, IsStale: false);

            cache.Set(CacheKey, fresh, new MemoryCacheEntryOptions
            {
                // The entry is kept for the stale fallback; freshness is checked above via FetchedAt.
                AbsoluteExpirationRelativeToNow = settings.StaleFallbackFor,
            });

            return fresh;
        }
        catch (CarbonApiUnavailableException ex)
        {
            if (cached is not null && now - cached.FetchedAt <= settings.StaleFallbackFor)
            {
                logger.LogWarning(ex, "Carbon Intensity API failed; serving data fetched at {FetchedAt}.", cached.FetchedAt);
                return cached with { IsStale = true };
            }

            logger.LogError(ex, "Carbon Intensity API failed and no cached data is available.");
            throw;
        }
    }
}
