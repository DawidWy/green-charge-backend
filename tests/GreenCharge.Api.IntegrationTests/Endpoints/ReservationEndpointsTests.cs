using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using GreenCharge.Api.Endpoints;
using GreenCharge.Api.IntegrationTests.Support;
using GreenCharge.Domain;
using GreenCharge.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

using Shouldly;

namespace GreenCharge.Api.IntegrationTests.Endpoints;

public sealed class ReservationEndpointsTests : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    // The fake clock is 2026-12-05 10:00Z.
    private static readonly DateTimeOffset Tomorrow10 = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private static readonly Guid Alice = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Bob = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private readonly PostgresFixture _db;
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public ReservationEndpointsTests(PostgresFixture db)
    {
        _db = db;
        _factory = new ApiFactory(db.ConnectionString);
        _client = _factory.CreateClient();
    }

    public Task InitializeAsync() => _db.ResetAsync();

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Lists_the_five_seeded_chargers()
    {
        List<ChargerResponse>? chargers = await _client.GetFromJsonAsync<List<ChargerResponse>>("/api/chargers");

        chargers.ShouldNotBeNull();
        chargers.Select(c => c.Id).ShouldBe([1, 2, 3, 4, 5]);
    }

    [Fact]
    public async Task Unknown_charger_is_404()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/chargers/99");

        await ShouldBeProblem(response, HttpStatusCode.NotFound, ErrorCodes.ChargerNotFound);
    }

    [Fact]
    public async Task Charging_window_for_a_charger_skips_its_reservations()
    {
        ChargingWindowResponse? best = await _client.GetFromJsonAsync<ChargingWindowResponse>("/api/charging-window?hours=2");
        best.ShouldNotBeNull();

        (await Reserve(Alice, 1, best.Start, 2)).StatusCode.ShouldBe(HttpStatusCode.Created);

        ChargingWindowResponse? onBusy =
            await _client.GetFromJsonAsync<ChargingWindowResponse>("/api/charging-window?hours=2&chargerId=1");
        onBusy.ShouldNotBeNull();
        (onBusy.Start < best.End && best.Start < onBusy.End).ShouldBeFalse();
        onBusy.CleanShare.ShouldBeLessThanOrEqualTo(best.CleanShare);

        ChargingWindowResponse? onFree =
            await _client.GetFromJsonAsync<ChargingWindowResponse>("/api/charging-window?hours=2&chargerId=2");
        onFree.ShouldNotBeNull();
        onFree.Start.ShouldBe(best.Start);
    }

    [Fact]
    public async Task Charging_window_for_unknown_charger_is_404()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/charging-window?hours=2&chargerId=99");

        await ShouldBeProblem(response, HttpStatusCode.NotFound, ErrorCodes.ChargerNotFound);
    }

    [Fact]
    public async Task Book_conflict_cancel_and_book_again()
    {
        HttpResponseMessage first = await Reserve(Alice, 1, Tomorrow10, 2);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        ReservationResponse? created = await first.Content.ReadFromJsonAsync<ReservationResponse>();
        created.ShouldNotBeNull();
        created.End.ShouldBe(Tomorrow10.AddHours(2));
        created.ChargerName.ShouldBe("Charger A1");

        HttpResponseMessage conflict = await Reserve(Bob, 1, Tomorrow10.AddHours(1), 2);
        JsonElement problem = await ShouldBeProblem(conflict, HttpStatusCode.Conflict, ErrorCodes.ReservationConflict);
        problem.GetProperty("conflicts").GetArrayLength().ShouldBe(1);
        problem.GetProperty("nextFreeStart").GetDateTimeOffset().ShouldBe(Tomorrow10.AddHours(2));

        HttpResponseMessage cancel = await Send(HttpMethod.Delete, $"/api/reservations/{created.Id}", Alice);
        cancel.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Reserve(Bob, 1, Tomorrow10.AddHours(1), 2)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Adjacent_reservations_do_not_collide()
    {
        (await Reserve(Alice, 2, Tomorrow10, 2)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Reserve(Bob, 2, Tomorrow10.AddHours(2), 1)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Reserve(Bob, 2, Tomorrow10.AddHours(-1), 1)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Missing_client_id_is_400()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/reservations/mine");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, ErrorCodes.MissingClientId);
    }

    [Fact]
    public async Task Malformed_client_id_is_400()
    {
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/reservations/mine");
        request.Headers.Add("X-Client-Id", "not-a-uuid");

        await ShouldBeProblem(await _client.SendAsync(request), HttpStatusCode.BadRequest, ErrorCodes.InvalidClientId);
    }

    [Fact]
    public async Task Invalid_request_lists_every_broken_rule()
    {
        HttpResponseMessage response = await Reserve(Alice, 1, new DateTimeOffset(2026, 12, 5, 9, 15, 0, TimeSpan.Zero), 7);

        JsonElement problem = await ShouldBeProblem(response, HttpStatusCode.BadRequest, ErrorCodes.StartInPast);
        problem.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString())
            .ShouldBe([ErrorCodes.StartInPast, ErrorCodes.StartNotAligned, ErrorCodes.InvalidDuration]);
    }

    [Fact]
    public async Task Charger_reservations_mark_my_own()
    {
        await Reserve(Alice, 3, Tomorrow10, 1);
        await Reserve(Bob, 3, Tomorrow10.AddHours(2), 1);

        HttpResponseMessage response = await Send(
            HttpMethod.Get,
            "/api/chargers/3/reservations?from=2026-12-06T00:00:00Z&to=2026-12-07T00:00:00Z",
            Alice);
        ChargerReservationsResponse? body = await response.Content.ReadFromJsonAsync<ChargerReservationsResponse>();

        body.ShouldNotBeNull();
        body.Reservations.Select(r => r.IsMine).ShouldBe([true, false]);
        body.Reservations[0].Id.ShouldNotBeNull();
        body.Reservations[1].Id.ShouldBeNull();
    }

    [Fact]
    public async Task Cancelling_someone_elses_reservation_is_404()
    {
        ReservationResponse created = await Created(await Reserve(Alice, 4, Tomorrow10, 1));

        HttpResponseMessage response = await Send(HttpMethod.Delete, $"/api/reservations/{created.Id}", Bob);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, ErrorCodes.ReservationNotFound);
    }

    [Fact]
    public async Task Cancelling_a_started_reservation_is_409_and_keeps_it_active()
    {
        ReservationResponse created = await Created(await Reserve(Alice, 4, Tomorrow10, 2));
        _factory.Time.SetUtcNow(Tomorrow10.AddMinutes(30));

        HttpResponseMessage response = await Send(HttpMethod.Delete, $"/api/reservations/{created.Id}", Alice);

        await ShouldBeProblem(response, HttpStatusCode.Conflict, ErrorCodes.ReservationAlreadyStarted);
        List<ReservationResponse>? mine = await (await Send(HttpMethod.Get, "/api/reservations/mine", Alice))
            .Content.ReadFromJsonAsync<List<ReservationResponse>>();
        mine.ShouldNotBeNull().Single().Id.ShouldBe(created.Id);
    }

    [Fact]
    public async Task Mine_returns_only_the_callers_reservations()
    {
        await Reserve(Alice, 5, Tomorrow10, 1);
        await Reserve(Bob, 5, Tomorrow10.AddHours(1), 1);

        List<ReservationResponse>? mine = await (await Send(HttpMethod.Get, "/api/reservations/mine", Alice))
            .Content.ReadFromJsonAsync<List<ReservationResponse>>();

        mine.ShouldNotBeNull().Single().Start.ShouldBe(Tomorrow10);
    }

    [Fact]
    public async Task Exports_ics_and_csv()
    {
        ReservationResponse created = await Created(await Reserve(Alice, 1, Tomorrow10, 2));

        HttpResponseMessage ics = await Send(HttpMethod.Get, "/api/reservations/mine/export.ics", Alice);
        ics.Content.Headers.ContentType?.MediaType.ShouldBe("text/calendar");
        string calendar = await ics.Content.ReadAsStringAsync();
        calendar.ShouldStartWith("BEGIN:VCALENDAR\r\n");
        calendar.ShouldContain($"UID:{created.Id}@greencharge\r\n");
        calendar.ShouldContain("DTSTART:20261206T100000Z\r\n");
        calendar.ShouldContain("DTEND:20261206T120000Z\r\n");

        HttpResponseMessage csv = await Send(HttpMethod.Get, "/api/reservations/mine/export.csv", Alice);
        csv.Content.Headers.ContentType?.MediaType.ShouldBe("text/csv");
        string[] lines = (await csv.Content.ReadAsStringAsync()).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines.Length.ShouldBe(2);
        lines[1].ShouldStartWith($"{created.Id},1,Charger A1,");
    }

    [Fact]
    public async Task Ten_parallel_posts_for_the_same_slot_create_exactly_one_reservation()
    {
        Guid[] clients = [.. Enumerable.Range(0, 10).Select(_ => Guid.NewGuid())];

        HttpResponseMessage[] responses = await Task.WhenAll(clients.Select(c => Reserve(c, 1, Tomorrow10, 2)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(9);

        await using AppDbContext db = _db.CreateDbContext();
        (await db.Reservations.CountAsync(r => r.ChargerId == 1)).ShouldBe(1);
    }

    [Fact]
    public async Task Parallel_posts_for_different_chargers_all_succeed()
    {
        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(1, 5).Select(chargerId => Reserve(Guid.NewGuid(), chargerId, Tomorrow10, 1)));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created);
    }

    [Fact]
    public async Task Returns_one_charger()
    {
        ChargerResponse? charger = await _client.GetFromJsonAsync<ChargerResponse>("/api/chargers/1");

        charger.ShouldNotBeNull();
        charger.Name.ShouldBe("Charger A1");
    }

    [Fact]
    public async Task Reserving_an_unknown_charger_is_404()
    {
        HttpResponseMessage response = await Reserve(Alice, 99, Tomorrow10, 1);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, ErrorCodes.ChargerNotFound);
    }

    [Fact]
    public async Task Reservations_of_an_unknown_charger_are_404()
    {
        HttpResponseMessage response = await Send(HttpMethod.Get, "/api/chargers/99/reservations", Alice);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, ErrorCodes.ChargerNotFound);
    }

    [Theory]
    [InlineData("from=2026-12-07T00:00:00Z&to=2026-12-06T00:00:00Z")]
    [InlineData("from=2026-12-06T00:00:00Z&to=2027-01-07T00:00:00Z")]
    public async Task Invalid_charger_reservations_range_is_400(string query)
    {
        HttpResponseMessage response = await Send(HttpMethod.Get, $"/api/chargers/1/reservations?{query}", Alice);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, ErrorCodes.InvalidRange);
    }

    [Fact]
    public async Task Charger_reservations_without_client_id_is_400()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/chargers/1/reservations");

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, ErrorCodes.MissingClientId);
    }

    [Fact]
    public async Task Cancelling_an_unknown_reservation_is_404()
    {
        HttpResponseMessage response = await Send(HttpMethod.Delete, $"/api/reservations/{Guid.NewGuid()}", Alice);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, ErrorCodes.ReservationNotFound);
    }

    [Fact]
    public async Task Cancelling_twice_is_204_both_times()
    {
        ReservationResponse created = await Created(await Reserve(Alice, 2, Tomorrow10, 1));

        (await Send(HttpMethod.Delete, $"/api/reservations/{created.Id}", Alice)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Send(HttpMethod.Delete, $"/api/reservations/{created.Id}", Alice)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Malformed_body_is_400()
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/reservations");
        request.Headers.Add("X-Client-Id", Alice.ToString());
        request.Content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json");

        HttpResponseMessage response = await _client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Ended_reservations_disappear_from_mine()
    {
        await Created(await Reserve(Alice, 3, Tomorrow10, 1));
        _factory.Time.SetUtcNow(Tomorrow10.AddHours(1));

        List<ReservationResponse>? mine = await (await Send(HttpMethod.Get, "/api/reservations/mine", Alice))
            .Content.ReadFromJsonAsync<List<ReservationResponse>>();

        mine.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    public async Task Database_rejects_overlapping_active_reservations_with_23P01()
    {
        await using AppDbContext db = _db.CreateDbContext();
        const string insert = """
            INSERT INTO reservations (id, charger_id, client_id, start_utc, end_utc, status, created_at_utc)
            VALUES (gen_random_uuid(), 1, gen_random_uuid(), {0}, {1}, 'Active', now())
            """;

        await db.Database.ExecuteSqlRawAsync(insert, Tomorrow10, Tomorrow10.AddHours(2));

        Exception exception = await Should.ThrowAsync<Exception>(
            () => db.Database.ExecuteSqlRawAsync(insert, Tomorrow10.AddHours(1), Tomorrow10.AddHours(3)));
        exception.IsExclusionViolation().ShouldBeTrue();
    }

    private Task<HttpResponseMessage> Reserve(Guid clientId, int chargerId, DateTimeOffset start, int hours) =>
        Send(HttpMethod.Post, "/api/reservations", clientId, new { chargerId, start, durationHours = hours });

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, Guid clientId, object? body = null)
    {
        using HttpRequestMessage request = new(method, url);
        request.Headers.Add("X-Client-Id", clientId.ToString());
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request);
    }

    private static async Task<ReservationResponse> Created(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ReservationResponse>()).ShouldNotBeNull();
    }

    private static async Task<JsonElement> ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().ShouldBe(code);
        return problem;
    }
}
