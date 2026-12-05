using System.Net;

using GreenCharge.Api.IntegrationTests.Support;
using GreenCharge.Domain;
using GreenCharge.Domain.Energy;
using GreenCharge.Infrastructure.CarbonIntensity;

using Shouldly;

namespace GreenCharge.Api.IntegrationTests.CarbonIntensity;

public class CarbonIntensityClientTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    private readonly FakeCarbonApiHandler _handler = new();

    private CarbonIntensityClient CreateClient() =>
        new(new HttpClient(_handler) { BaseAddress = FakeCarbonApiHandler.BaseAddress });

    [Fact]
    public async Task Requests_today_00_00_to_day_after_tomorrow_plus_one_00_00()
    {
        await CreateClient().GetGenerationAsync(Today, CancellationToken.None);

        _handler.Requests.ShouldHaveSingleItem().AbsolutePath
            .ShouldBe("/generation/2026-12-05T00:00Z/2026-12-08T00:00Z");
    }

    [Fact]
    public async Task Summer_request_uses_uk_midnight_in_utc()
    {
        await CreateClient().GetGenerationAsync(new DateOnly(2026, 7, 1), CancellationToken.None);

        _handler.Requests.ShouldHaveSingleItem().AbsolutePath
            .ShouldBe("/generation/2026-06-30T23:00Z/2026-07-03T23:00Z");
    }

    [Fact]
    public async Task Interval_ending_at_requested_from_is_filtered_out()
    {
        FakeCarbonApiHandler.FixtureJson.ShouldContain("\"from\":\"2026-12-04T23:30Z\"");

        IReadOnlyList<HalfHourInterval> intervals = await CreateClient().GetGenerationAsync(Today, CancellationToken.None);

        intervals.ShouldNotContain(i => i.StartUtc == new DateTimeOffset(2026, 12, 4, 23, 30, 0, TimeSpan.Zero));
        intervals[0].StartUtc.ShouldBe(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
        intervals.ShouldAllBe(i => i.UkDate >= Today);
    }

    [Fact]
    public async Task Parses_all_fixture_intervals_with_full_mix()
    {
        IReadOnlyList<HalfHourInterval> intervals = await CreateClient().GetGenerationAsync(Today, CancellationToken.None);

        // 131 in the fixture minus the prepended 2026-12-04T23:30Z interval.
        intervals.Count.ShouldBe(130);
        intervals[^1].EndUtc.ShouldBe(new DateTimeOffset(2026, 12, 7, 17, 0, 0, TimeSpan.Zero));
        intervals.ShouldAllBe(i => i.Mix.Count == FuelTypes.All.Count);
        intervals.ShouldAllBe(i => Math.Abs(i.Mix.Values.Sum() - 100) < 0.5);
        intervals.Zip(intervals.Skip(1)).ShouldAllBe(pair => pair.First.EndUtc == pair.Second.StartUtc);

        // First interval of the day, straight from the fixture.
        intervals[0].ShareOf(FuelType.Wind).ShouldBe(27);
        intervals[0].ShareOf(FuelType.Gas).ShouldBe(48.1);
    }

    [Fact]
    public async Task Unknown_fuels_are_ignored()
    {
        _handler.Respond = _ => FakeCarbonApiHandler.Json("""
            {"data":[{"from":"2026-12-05T00:00Z","to":"2026-12-05T00:30Z","generationmix":[
              {"fuel":"wind","perc":60},{"fuel":"fusion","perc":40}]}]}
            """);

        IReadOnlyList<HalfHourInterval> intervals = await CreateClient().GetGenerationAsync(Today, CancellationToken.None);

        intervals.ShouldHaveSingleItem().Mix.Keys.ShouldBe([FuelType.Wind]);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Http_error_becomes_carbon_api_unavailable(HttpStatusCode status)
    {
        _handler.Fail(status);

        CarbonApiUnavailableException ex = await Should.ThrowAsync<CarbonApiUnavailableException>(
            () => CreateClient().GetGenerationAsync(Today, CancellationToken.None));

        ex.Code.ShouldBe(ErrorCodes.CarbonApiUnavailable);
        ex.InnerException.ShouldBeOfType<HttpRequestException>();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"data":[{"from":"yesterday","generationmix":[]}]}""")]
    [InlineData("""{"data":[{"from":"2026-12-05T00:10Z","generationmix":[]}]}""")]
    public async Task Malformed_payload_becomes_carbon_api_unavailable(string json)
    {
        _handler.Respond = _ => FakeCarbonApiHandler.Json(json);

        await Should.ThrowAsync<CarbonApiUnavailableException>(
            () => CreateClient().GetGenerationAsync(Today, CancellationToken.None));
    }

    [Fact]
    public async Task Network_failure_becomes_carbon_api_unavailable()
    {
        _handler.Respond = _ => throw new HttpRequestException("connection refused");

        await Should.ThrowAsync<CarbonApiUnavailableException>(
            () => CreateClient().GetGenerationAsync(Today, CancellationToken.None));
    }

    [Fact]
    public async Task Caller_cancellation_is_not_reported_as_api_failure()
    {
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => CreateClient().GetGenerationAsync(Today, cts.Token));
    }
}
