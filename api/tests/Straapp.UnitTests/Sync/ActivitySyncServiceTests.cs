using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Straapp.Application.Strava;
using Straapp.Application.Strava.Models;
using Straapp.Application.Sync;
using Straapp.Domain.Sync;

namespace Straapp.UnitTests.Sync;

public class ActivitySyncServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeStravaClient _strava = new();
    private readonly FakeActivityRepository _activities = new();
    private readonly FakeAthleteRepository _athletes = new();
    private readonly FakeSyncRunRepository _runs = new();
    private readonly SyncStatus _status = new();
    private readonly FakeTimeProvider _time = new(Now);

    private ActivitySyncService Service => new(
        _strava, _activities, _athletes, _status, new SyncHistory(_runs, _time, NullLogger<SyncHistory>.Instance),
        _time, NullLogger<ActivitySyncService>.Instance);

    private void AddActivity(long id, int day, string? gearId = null) =>
        _strava.Activities.Add(new SummaryActivity
        {
            Id = id,
            Name = $"Activity {id}",
            SportType = "Run",
            StartDate = new DateTimeOffset(2026, 9, day, 8, 0, 0, TimeSpan.Zero),
            StartDateLocal = new DateTimeOffset(2026, 9, day, 10, 0, 0, TimeSpan.Zero),
            GearId = gearId,
        });

    [Fact]
    public async Task Fetches_only_missing_activities_newest_first()
    {
        AddActivity(1, 1);
        AddActivity(2, 3);
        AddActivity(3, 2);
        _activities.StoredIds.Add(2);

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        Assert.Equal([3L, 1L], _strava.DetailRequests);
        Assert.Equal([3L, 1L], _activities.Replaced.Select(a => a.Id));
        var progress = _status.Current;
        Assert.Equal(SyncState.Completed, progress.State);
        Assert.Equal(3, progress.Total);
        Assert.Equal(1, progress.Skipped);
        Assert.Equal(2, progress.Synced);
        Assert.Equal(0, progress.Remaining);
        Assert.Equal("Done.", progress.Message);
    }

    [Fact]
    public async Task Force_fetches_stored_activities_again()
    {
        AddActivity(1, 1);
        _activities.StoredIds.Add(1);

        await Service.SyncAsync(year: null, force: true, SyncSource.Manual);

        Assert.Equal([1L], _strava.DetailRequests);
    }

    [Fact]
    public async Task One_year_counts_activities_by_their_local_date()
    {
        _strava.Activities.Add(new SummaryActivity
        {
            Id = 1,
            StartDate = new DateTimeOffset(2025, 12, 31, 23, 30, 0, TimeSpan.Zero),
            StartDateLocal = new DateTimeOffset(2026, 1, 1, 0, 30, 0, TimeSpan.Zero),
        });
        _strava.Activities.Add(new SummaryActivity
        {
            Id = 2,
            StartDate = new DateTimeOffset(2025, 12, 31, 10, 0, 0, TimeSpan.Zero),
            StartDateLocal = new DateTimeOffset(2025, 12, 31, 11, 0, 0, TimeSpan.Zero),
        });

        await Service.SyncAsync(year: 2026, force: false, SyncSource.Manual);

        Assert.Equal([1L], _strava.DetailRequests);
        Assert.Equal(2026, _status.Current.Year);
    }

    [Fact]
    public async Task A_broken_activity_is_reported_and_the_rest_carry_on()
    {
        AddActivity(1, 2);
        AddActivity(2, 1);
        _strava.DetailFailures[1] = new StravaApiException(HttpStatusCode.InternalServerError, "Strava broke");

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        Assert.Equal([2L], _activities.Replaced.Select(a => a.Id));
        var progress = _status.Current;
        Assert.Equal(SyncState.Completed, progress.State);
        Assert.Equal(["1: Strava broke"], progress.Errors);
        Assert.Contains("1 activities failed", progress.Message);
    }

    [Fact]
    public async Task The_rate_limit_stops_the_sync_and_says_when_to_retry()
    {
        AddActivity(1, 2);
        AddActivity(2, 1);
        _strava.DetailFailures[1] = new StravaRateLimitException("Limit reached.", new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero));

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        Assert.Empty(_activities.Replaced);
        Assert.Equal([1L], _strava.DetailRequests);
        var progress = _status.Current;
        Assert.Equal(SyncState.Failed, progress.State);
        Assert.Equal("Limit reached. Run the sync again after 2026-10-01 00:00:00Z; stored activities are skipped.", progress.Message);
        Assert.NotNull(progress.FinishedAt);
    }

    [Fact]
    public async Task Activity_zones_are_not_asked_for_again_after_a_refusal()
    {
        AddActivity(1, 3);
        AddActivity(2, 2);
        AddActivity(3, 1);
        _strava.ZonesAllowed = false;

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        Assert.Equal(1, _strava.ZoneRequests);
        Assert.Equal(3, _activities.Replaced.Count);
    }

    [Fact]
    public async Task Stores_the_athlete_and_every_piece_of_gear_used()
    {
        _strava.Athlete = new DetailedAthlete { Id = 7, Firstname = "Ada", Bikes = [new SummaryGear { Id = "b1" }] };
        AddActivity(1, 1, gearId: "g2");
        AddActivity(2, 2, gearId: "");

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        Assert.Equal(7, _athletes.Athlete?.Id);
        Assert.Equal(["b1", "g2"], _athletes.Gear.Select(g => g.Id).Order());
        Assert.All(_athletes.Gear, g => Assert.Equal(7, g.AthleteId));
    }

    [Fact]
    public async Task Records_a_completed_sync_when_it_starts_and_when_it_ends()
    {
        AddActivity(1, 3);
        AddActivity(2, 2);
        AddActivity(3, 1);
        _activities.StoredIds.Add(3);
        _strava.DetailFailures[2] = new StravaApiException(HttpStatusCode.InternalServerError, "Strava broke");
        _strava.OnDetailRequest = id =>
        {
            Assert.Equal(SyncRunState.Running, Assert.Single(_runs.Runs).State);
            _time.Advance(TimeSpan.FromMinutes(1));
        };

        await Service.SyncAsync(year: 2026, force: false, SyncSource.Scheduled);

        Assert.Equal([SyncRunState.Running, SyncRunState.Completed], _runs.Saves);
        var run = Assert.Single(_runs.Runs);
        Assert.Equal(SyncRunState.Completed, run.State);
        Assert.Equal(SyncSource.Scheduled, run.Source);
        Assert.Equal(2026, run.Year);
        Assert.Equal(Now, run.StartedAt);
        Assert.Equal(Now.AddMinutes(2), run.FinishedAt);
        Assert.Equal((3, 1, 1, 1), (run.Total, run.Skipped, run.Synced, run.ErrorCount));
        Assert.Equal(["2: Strava broke"], run.Errors);
        Assert.Equal(_status.Current.Message, run.Message);
    }

    [Fact]
    public async Task Records_a_sync_that_failed()
    {
        AddActivity(1, 2);
        AddActivity(2, 1);
        _strava.DetailFailures[2] = new InvalidOperationException("Something broke");

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        var run = Assert.Single(_runs.Runs);
        Assert.Equal(SyncRunState.Failed, run.State);
        Assert.Equal(SyncSource.Manual, run.Source);
        Assert.Null(run.Year);
        Assert.Equal((2, 0, 1, 0), (run.Total, run.Skipped, run.Synced, run.ErrorCount));
        Assert.Equal("Something broke", run.Message);
        Assert.Equal(Now, run.FinishedAt);
    }

    [Fact]
    public async Task Records_a_sync_stopped_by_the_rate_limit()
    {
        AddActivity(1, 2);
        AddActivity(2, 1);
        _strava.DetailFailures[2] = new StravaRateLimitException("Limit reached.", new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero));

        await Service.SyncAsync(year: null, force: false, SyncSource.Scheduled);

        var run = Assert.Single(_runs.Runs);
        Assert.Equal(SyncRunState.Failed, run.State);
        Assert.Equal((2, 1), (run.Total, run.Synced));
        Assert.StartsWith("Limit reached.", run.Message);
    }

    [Fact]
    public async Task Records_a_sync_stopped_by_the_API_shutting_down()
    {
        AddActivity(1, 2);
        AddActivity(2, 1);
        using var shutdown = new CancellationTokenSource();
        _strava.OnDetailRequest = id =>
        {
            if (id == 2) shutdown.Cancel();
        };

        // The fake refuses to save with a cancelled token, like the real database.
        await Service.SyncAsync(year: null, force: false, SyncSource.Scheduled, shutdown.Token);

        var run = Assert.Single(_runs.Runs);
        Assert.Equal(SyncRunState.Failed, run.State);
        Assert.Equal((2, 1), (run.Total, run.Synced));
        Assert.Equal("Stopped because the API shut down. Run it again to continue.", run.Message);
        Assert.Equal(Now, run.FinishedAt);
    }

    [Fact]
    public async Task A_request_that_timed_out_is_not_mistaken_for_a_shutdown()
    {
        AddActivity(1, 1);
        _strava.DetailFailures[1] = new TaskCanceledException("Timed out");

        await Service.SyncAsync(year: null, force: false, SyncSource.Scheduled);

        Assert.Equal("Strava did not answer in time. Run it again to continue.", Assert.Single(_runs.Runs).Message);
    }

    [Fact]
    public async Task A_history_that_cannot_be_saved_does_not_stop_the_sync()
    {
        AddActivity(1, 1);
        _runs.WriteFailure = new InvalidOperationException("Database trouble");

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        Assert.Equal([1L], _activities.Replaced.Select(a => a.Id));
        Assert.Equal(SyncState.Completed, _status.Current.State);
        Assert.Empty(_runs.Runs);
    }

    [Fact]
    public async Task A_sync_whose_start_was_not_recorded_is_still_recorded_at_the_end()
    {
        AddActivity(1, 1);
        _runs.WriteFailure = new InvalidOperationException("Database trouble");
        _strava.OnDetailRequest = _ => _runs.WriteFailure = null;

        await Service.SyncAsync(year: null, force: false, SyncSource.Manual);

        Assert.Equal(SyncRunState.Completed, Assert.Single(_runs.Runs).State);
    }
}
