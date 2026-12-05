using GreenCharge.Api.IntegrationTests.Support;
using GreenCharge.Infrastructure.CarbonIntensity;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

using Shouldly;

namespace GreenCharge.Api.IntegrationTests.CarbonIntensity;

public sealed class EnergyIntervalsProviderTests : IDisposable
{
    private readonly FakeCarbonApiHandler _handler = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero));
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly EnergyIntervalsProvider _provider;

    public EnergyIntervalsProviderTests()
    {
        CarbonIntensityClient client = new(new HttpClient(_handler) { BaseAddress = FakeCarbonApiHandler.BaseAddress });
        _provider = new EnergyIntervalsProvider(
            client,
            _cache,
            _time,
            Options.Create(new CarbonIntensityOptions()),
            NullLogger<EnergyIntervalsProvider>.Instance);
    }

    public void Dispose() => _cache.Dispose();

    [Fact]
    public async Task First_call_fetches_fresh_data()
    {
        IntervalsSnapshot snapshot = await _provider.GetAsync(CancellationToken.None);

        snapshot.IsStale.ShouldBeFalse();
        snapshot.FetchedAt.ShouldBe(_time.GetUtcNow());
        snapshot.UkDate.ShouldBe(new DateOnly(2026, 12, 5));
        snapshot.Intervals.Count.ShouldBe(130);
        _handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Data_is_served_from_cache_for_15_minutes()
    {
        await _provider.GetAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(14));

        await _provider.GetAsync(CancellationToken.None);

        _handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Data_is_refetched_after_15_minutes()
    {
        await _provider.GetAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(15));

        IntervalsSnapshot snapshot = await _provider.GetAsync(CancellationToken.None);

        _handler.Requests.Count.ShouldBe(2);
        snapshot.FetchedAt.ShouldBe(_time.GetUtcNow());
    }

    [Fact]
    public async Task Data_is_refetched_after_uk_midnight_even_if_recent()
    {
        _time.SetUtcNow(new DateTimeOffset(2026, 12, 5, 23, 55, 0, TimeSpan.Zero));
        await _provider.GetAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(10));

        IntervalsSnapshot snapshot = await _provider.GetAsync(CancellationToken.None);

        _handler.Requests.Count.ShouldBe(2);
        _handler.Requests[^1].AbsolutePath.ShouldStartWith("/generation/2026-12-06T00:00Z/");
        snapshot.UkDate.ShouldBe(new DateOnly(2026, 12, 6));
    }

    [Fact]
    public async Task Api_failure_serves_cached_data_up_to_2_hours_old_as_stale()
    {
        IntervalsSnapshot original = await _provider.GetAsync(CancellationToken.None);
        _handler.Fail();
        _time.Advance(TimeSpan.FromHours(2));

        IntervalsSnapshot snapshot = await _provider.GetAsync(CancellationToken.None);

        snapshot.IsStale.ShouldBeTrue();
        snapshot.FetchedAt.ShouldBe(original.FetchedAt);
        snapshot.Intervals.ShouldBe(original.Intervals);
    }

    [Fact]
    public async Task Api_failure_with_data_older_than_2_hours_throws()
    {
        await _provider.GetAsync(CancellationToken.None);
        _handler.Fail();
        _time.Advance(TimeSpan.FromHours(2).Add(TimeSpan.FromMinutes(1)));

        await Should.ThrowAsync<CarbonApiUnavailableException>(() => _provider.GetAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Api_failure_without_cache_throws()
    {
        _handler.Fail();

        await Should.ThrowAsync<CarbonApiUnavailableException>(() => _provider.GetAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Recovery_after_failure_returns_fresh_data()
    {
        await _provider.GetAsync(CancellationToken.None);
        _handler.Fail();
        _time.Advance(TimeSpan.FromMinutes(20));
        (await _provider.GetAsync(CancellationToken.None)).IsStale.ShouldBeTrue();

        _handler.Respond = _ => FakeCarbonApiHandler.Json(FakeCarbonApiHandler.FixtureJson);
        IntervalsSnapshot snapshot = await _provider.GetAsync(CancellationToken.None);

        snapshot.IsStale.ShouldBeFalse();
        snapshot.FetchedAt.ShouldBe(_time.GetUtcNow());
    }
}
