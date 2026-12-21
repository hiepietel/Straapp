using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Straapp.Application.Sync;

namespace Straapp.UnitTests.Sync;

public class SyncScheduleTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 30, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(Start);
    private readonly FakeStravaAuthService _auth = new() { IsSignedIn = true };

    private SyncSchedule NewSchedule(bool enabled = true) =>
        new(_auth, Options.Create(new SyncOptions { Enabled = enabled, IntervalHours = 6 }), _time);

    [Fact]
    public void Before_the_first_run_the_next_one_is_at_the_next_check()
    {
        var schedule = NewSchedule();
        Assert.Equal(Start.AddMinutes(1), schedule.NextRunAt);

        _time.Advance(SyncSchedule.CheckEvery);
        _auth.IsSignedIn = false;
        Assert.False(schedule.IsDue());

        // Logging in between two checks: the sync starts at the next one.
        _time.Advance(TimeSpan.FromSeconds(20));
        _auth.IsSignedIn = true;
        Assert.Equal(Start.AddMinutes(2), schedule.NextRunAt);
    }

    [Fact]
    public void After_a_run_the_next_one_is_an_interval_later()
    {
        var schedule = NewSchedule();
        _time.Advance(SyncSchedule.CheckEvery);
        Assert.True(schedule.IsDue());
        schedule.MarkStarted();
        var next = Start.AddMinutes(1).AddHours(6);

        Assert.Equal(next, schedule.NextRunAt);

        _time.SetUtcNow(next.AddMinutes(-1));
        Assert.False(schedule.IsDue());
        Assert.Equal(next, schedule.NextRunAt);

        _time.SetUtcNow(next);
        Assert.True(schedule.IsDue());
    }

    [Fact]
    public void A_due_run_that_could_not_start_is_tried_again_at_the_next_check()
    {
        var schedule = NewSchedule();
        schedule.MarkStarted();
        _time.Advance(TimeSpan.FromHours(6));

        // Another sync is still running, so this one is never marked as started.
        Assert.True(schedule.IsDue());

        Assert.Equal(Start.AddHours(6).AddMinutes(1), schedule.NextRunAt);
        _time.Advance(SyncSchedule.CheckEvery);
        Assert.True(schedule.IsDue());
    }

    [Fact]
    public void Nothing_is_planned_when_the_schedule_is_off()
    {
        var schedule = NewSchedule(enabled: false);

        Assert.Null(schedule.NextRunAt);
        Assert.False(schedule.IsDue());
    }

    [Fact]
    public void Nothing_is_planned_while_nobody_is_logged_in()
    {
        _auth.IsSignedIn = false;
        var schedule = NewSchedule();

        Assert.Null(schedule.NextRunAt);
        Assert.False(schedule.IsDue());

        // Also after a run, once the athlete logs out.
        _auth.IsSignedIn = true;
        schedule.MarkStarted();
        _auth.IsSignedIn = false;
        Assert.Null(schedule.NextRunAt);
    }
}
