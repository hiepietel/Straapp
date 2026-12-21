using Microsoft.Extensions.Time.Testing;
using Straapp.Application.Abstractions;
using Straapp.Application.GearStats;
using Straapp.Application.Heatmap;
using Straapp.Domain.Activities;
using Straapp.Domain.Athletes;

namespace Straapp.UnitTests.Heatmap;

public sealed class HeatmapServiceTests : IDisposable
{
    /// <summary>Two points about 1.1 km apart, near 38.5 N 120.2 W and 41 N 110 W (made up).</summary>
    private const string Here = "_p~iF~ps|U_c@_c@";
    private const string Elsewhere = "_ibbG~cxaT_c@_c@";

    private readonly FakeActivityRepository _activities = new();
    private readonly FakeAthleteRepository _athletes = new();
    private readonly FakeTimeProvider _time = new();
    private readonly HeatmapCache _cache;

    public HeatmapServiceTests() => _cache = new HeatmapCache(_time);

    public void Dispose() => _cache.Dispose();

    private void AddRoute(
        long id, string? gearId, string? sportType = "Ride", string? type = null, DateOnly? date = null, long athleteId = 1, string polyline = Here)
    {
        if (!_activities.Routes.TryGetValue(athleteId, out var routes)) _activities.Routes[athleteId] = routes = [];
        routes.Add(new ActivityRoute(id, $"Route {id}", sportType, type, date ?? new DateOnly(2026, 5, 1), 1000, gearId, polyline));
    }

    // Scoped per request in the app; only the cache outlives them.
    private HeatmapService Service => new(_activities, _athletes, _cache);

    [Fact]
    public async Task Both_days_are_included()
    {
        AddRoute(1, null, date: new DateOnly(2025, 12, 31));
        AddRoute(2, null, date: new DateOnly(2026, 1, 1));
        AddRoute(3, null, date: new DateOnly(2026, 1, 31));
        AddRoute(4, null, date: new DateOnly(2026, 2, 1));

        Assert.Equal(2, (await Service.GetReportAsync(1, new(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)))).Activities);
        Assert.Equal(3, (await Service.GetReportAsync(1, new(From: new DateOnly(2026, 1, 1)))).Activities);
        Assert.Equal(4, (await Service.GetReportAsync(1, new())).Activities);
    }

    [Fact]
    public async Task Sports_fall_back_to_the_old_type_and_empty_gear_is_none()
    {
        AddRoute(1, "", sportType: null, type: "Hike");
        AddRoute(2, null, sportType: null, type: null);

        var report = await Service.GetReportAsync(1, new());

        Assert.Equal(["Hike", "Other"], report.SportTypes);
        Assert.Equal([SportGroup.Walk, SportGroup.Other], report.Sports);
        Assert.Empty(report.Gear);
        Assert.Equal([""], report.GearIds);
    }

    [Fact]
    public async Task Gear_is_listed_most_used_first_whatever_the_filter()
    {
        _athletes.Gear.Add(new Gear { Id = "b2", Name = "Gravel", Kind = GearKind.Bike, Retired = true });
        AddRoute(1, "b1");
        AddRoute(2, "b2");
        AddRoute(3, "b2");
        AddRoute(4, null);

        var report = await Service.GetReportAsync(1, new(GearIds: ["b1"]));

        Assert.Equal(
            [new GearLabel("b2", "Gravel", GearKind.Bike, true), new GearLabel("b1", "Gear b1", GearKind.Bike, false)],
            report.Gear);
        Assert.Equal(["b1"], report.GearIds);
        Assert.Equal(1, report.Activities);
        Assert.Equal(1000, report.Distance);
    }

    [Fact]
    public async Task A_choice_that_is_not_in_the_date_range_is_ignored()
    {
        AddRoute(1, "b1", date: new DateOnly(2025, 1, 1));
        AddRoute(2, "b2", sportType: "Run");

        var report = await Service.GetReportAsync(1, new(From: new DateOnly(2026, 1, 1), SportTypes: ["Ride"], GearIds: ["b1"]));

        Assert.Equal(1, report.Activities);
    }

    [Fact]
    public async Task Without_routes_the_report_is_empty()
    {
        AddRoute(1, null, polyline: "??");

        var report = await Service.GetReportAsync(1, new());

        Assert.Equal((0, 0), (report.Activities, report.BusiestCount));
        Assert.Null(report.Bounds);
        Assert.Empty(await Service.GetSpotsAsync(1, new(), report.Version, SpotKind.Both, 200, 1));
    }

    [Fact]
    public async Task An_athlete_only_ever_gets_their_own_routes()
    {
        AddRoute(1, "b1");
        AddRoute(2, "b1");
        AddRoute(3, null, sportType: "Run", athleteId: 2, polyline: Elsewhere);

        var mine = await Service.GetReportAsync(1, new());
        var theirs = await Service.GetReportAsync(2, new());

        Assert.Equal((2, 1), (mine.Activities, theirs.Activities));
        Assert.Equal(["Run"], theirs.SportTypes);
        Assert.Empty(theirs.Gear);
        // The other athlete's version opens nothing: every lookup goes by athlete first.
        foreach (var version in new[] { null, mine.Version, theirs.Version })
        {
            var tile = await Service.GetTileAsync(2, new(), version, 0, 0, 0, HeatmapGrouping.Sport);
            Assert.Equal(["run"], tile.Groups.Select(g => g.Key));
            Assert.Equal(0, (await Service.GetActivitiesNearAsync(2, new(), version, 38.5, -120.2, 100)).Count);
            Assert.Equal([1, 2], (await Service.GetActivitiesNearAsync(1, new(), version, 38.5, -120.2, 100)).Newest.Select(a => a.Id).Order());
            Assert.Equal(1, (await Service.GetSpotsAsync(2, new(), version, SpotKind.Start, 200, 1)).Sum(s => s.Starts));
            Assert.Empty((await Service.GetCoveredGroundAsync(2, new(), version, 38, -121, 39, -120)).Cells);
        }
    }

    [Fact]
    public async Task Activities_at_a_place_are_all_counted_and_the_newest_listed_first()
    {
        for (var i = 1; i <= 12; i++) AddRoute(i, null, date: new DateOnly(2026, 1, i));

        var here = await Service.GetActivitiesNearAsync(1, new(), null, 38.5, -120.2, 50);

        Assert.Equal(12, here.Count);
        Assert.Equal([12, 11, 10, 9, 8, 7, 6, 5], here.Newest.Select(a => a.Id));
    }

    [Fact]
    public async Task Tiles_of_a_report_are_cut_without_asking_the_database_again()
    {
        AddRoute(1, null);
        var version = (await Service.GetReportAsync(1, new())).Version;

        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Service.GetTileAsync(1, new(), version, 3, i, 0, HeatmapGrouping.Heat)));

        Assert.Equal((1, 1), (_activities.VersionReads, _activities.RouteLoads));
    }

    [Fact]
    public async Task Requests_at_the_same_time_load_the_routes_once()
    {
        AddRoute(1, null);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Service.GetReportAsync(1, new()))));

        Assert.Equal(1, _activities.RouteLoads);
    }

    [Fact]
    public async Task A_new_activity_shows_in_the_next_report()
    {
        AddRoute(1, null);
        await Service.GetReportAsync(1, new());
        AddRoute(2, null);

        Assert.Equal(2, (await Service.GetReportAsync(1, new())).Activities);
    }

    [Fact]
    public async Task A_replaced_activity_shows_in_the_next_report()
    {
        AddRoute(1, null);
        await Service.GetReportAsync(1, new());
        _activities.Routes[1].Clear();
        AddRoute(1, "b1");
        _activities.LastSyncedAt = new DateTimeOffset(2026, 5, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(["b1"], (await Service.GetReportAsync(1, new())).GearIds);
    }

    [Fact]
    public async Task A_cancelled_request_does_not_stop_the_next_one()
    {
        AddRoute(1, null);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service.GetReportAsync(1, new(), cancelled.Token));

        Assert.Equal(1, (await Service.GetReportAsync(1, new())).Activities);
    }

    [Fact]
    public async Task Routes_are_forgotten_after_a_while_without_requests()
    {
        AddRoute(1, null);
        var version = (await Service.GetReportAsync(1, new())).Version;

        _time.Advance(HeatmapCache.Idle - TimeSpan.FromSeconds(1));
        await Service.GetTileAsync(1, new(), version, 0, 0, 0, HeatmapGrouping.Heat);
        _time.Advance(HeatmapCache.Idle - TimeSpan.FromSeconds(1));
        await Service.GetTileAsync(1, new(), version, 0, 0, 0, HeatmapGrouping.Heat);
        Assert.Equal(1, _activities.RouteLoads);

        _time.Advance(HeatmapCache.Idle);
        await Service.GetTileAsync(1, new(), version, 0, 0, 0, HeatmapGrouping.Heat);
        Assert.Equal(2, _activities.RouteLoads);
    }
}
