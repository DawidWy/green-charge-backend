using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using GreenCharge.Api.Endpoints;
using GreenCharge.Api.IntegrationTests.Support;
using GreenCharge.Domain;

using Microsoft.AspNetCore.Mvc;

using Shouldly;

namespace GreenCharge.Api.IntegrationTests.Endpoints;

public sealed class EnergyEndpointsTests : IDisposable
{
    private static readonly DateTimeOffset Tomorrow = new(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ForecastEnd = new(2026, 12, 7, 17, 0, 0, TimeSpan.Zero);

    // A fresh factory per test: the memory cache must not leak between tests.
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public EnergyEndpointsTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Energy_mix_returns_three_days_with_one_cleanest()
    {
        EnergyMixResponse? body = await _client.GetFromJsonAsync<EnergyMixResponse>("/api/energy-mix");

        body.ShouldNotBeNull();
        body.IsStale.ShouldBeFalse();
        body.Days.Select(d => d.Date).ShouldBe(
            [new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 7)]);
        body.Days.Select(d => d.IntervalCount).ShouldBe([48, 48, 34]);
        body.Days.Select(d => d.IsComplete).ShouldBe([true, true, false]);
        body.Days.Count(d => d.IsCleanest).ShouldBe(1);
        body.Days.ShouldAllBe(d => d.Fuels.Count == 9 && d.Fuels.ContainsKey("wind"));
    }

    [Fact]
    public async Task Energy_mix_uses_camel_case_json()
    {
        using JsonDocument json = JsonDocument.Parse(await _client.GetStringAsync("/api/energy-mix"));

        JsonElement day = json.RootElement.GetProperty("days")[0];
        day.GetProperty("cleanShare").GetDouble().ShouldBeInRange(0, 100);
        day.GetProperty("isCleanest").ValueKind.ShouldBeOneOf(JsonValueKind.True, JsonValueKind.False);
        json.RootElement.GetProperty("isStale").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Intervals_start_today_without_the_prepended_one()
    {
        IntervalsResponse? body = await _client.GetFromJsonAsync<IntervalsResponse>("/api/energy-mix/intervals");

        body.ShouldNotBeNull();
        body.Intervals.Count.ShouldBe(130);
        body.Intervals[0].From.ShouldBe(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero));
        body.Intervals[^1].To.ShouldBe(ForecastEnd);
    }

    [Fact]
    public async Task Repeated_requests_hit_the_carbon_api_once()
    {
        await _client.GetAsync("/api/energy-mix");
        await _client.GetAsync("/api/energy-mix/intervals");
        await _client.GetAsync("/api/charging-window?hours=2");

        _factory.CarbonApi.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public async Task Charging_window_lies_within_tomorrow_and_the_forecast(int hours)
    {
        ChargingWindowResponse? window =
            await _client.GetFromJsonAsync<ChargingWindowResponse>($"/api/charging-window?hours={hours}");

        window.ShouldNotBeNull();
        window.Hours.ShouldBe(hours);
        (window.End - window.Start).ShouldBe(TimeSpan.FromHours(hours));
        window.Start.ShouldBeGreaterThanOrEqualTo(Tomorrow);
        window.End.ShouldBeLessThanOrEqualTo(ForecastEnd);
        window.CleanShare.ShouldBeInRange(0, 100);
    }

    [Theory]
    [InlineData("?hours=7")]
    [InlineData("?hours=0")]
    [InlineData("")]
    public async Task Charging_window_with_invalid_hours_returns_400_with_code(string query)
    {
        HttpResponseMessage response = await _client.GetAsync($"/api/charging-window{query}");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidDuration);
        _factory.CarbonApi.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Charging_window_with_non_numeric_hours_returns_400_with_code()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/charging-window?hours=abc");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "BAD_REQUEST");
    }

    [Fact]
    public async Task Charging_window_without_enough_data_returns_404_with_code()
    {
        _factory.CarbonApi.Respond = _ => FakeCarbonApiHandler.Json("""{"data":[]}""");

        HttpResponseMessage response = await _client.GetAsync("/api/charging-window?hours=1");

        await ShouldBeProblem(response, HttpStatusCode.NotFound, ErrorCodes.ChargingWindowNotFound);
    }

    [Fact]
    public async Task Carbon_api_failure_without_cache_returns_503_with_code()
    {
        // 400 from upstream is not retried by the resilience handler, so the test stays fast.
        _factory.CarbonApi.Fail(HttpStatusCode.BadRequest);

        HttpResponseMessage response = await _client.GetAsync("/api/energy-mix");

        await ShouldBeProblem(response, HttpStatusCode.ServiceUnavailable, ErrorCodes.CarbonApiUnavailable);
    }

    [Fact]
    public async Task Carbon_api_failure_with_recent_cache_returns_stale_data()
    {
        await _client.GetAsync("/api/energy-mix");
        _factory.CarbonApi.Fail(HttpStatusCode.BadRequest);
        _factory.Time.Advance(TimeSpan.FromMinutes(30));

        EnergyMixResponse? body = await _client.GetFromJsonAsync<EnergyMixResponse>("/api/energy-mix");

        body.ShouldNotBeNull();
        body.IsStale.ShouldBeTrue();
        _factory.CarbonApi.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Health_returns_200()
    {
        HttpResponseMessage response = await _client.GetAsync("/health");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/docs")]
    public async Task Api_documentation_is_served(string path)
    {
        HttpResponseMessage response = await _client.GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe((int)status);
        problem.Extensions["code"]!.ToString().ShouldBe(code);
    }
}
