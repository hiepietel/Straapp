using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Straapp.Application.Sync;
using Straapp.Domain.Sync;

namespace Straapp.UnitTests.Sync;

public class SyncHistoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeSyncRunRepository _runs = new();

    private SyncHistory History => new(_runs, new FakeTimeProvider(Now), NullLogger<SyncHistory>.Instance);

    /// <summary>Run 1 is the oldest.</summary>
    private void AddRuns(int count, SyncRunState state = SyncRunState.Completed)
    {
        for (var id = 1; id <= count; id++)
        {
            _runs.Runs.Add(new SyncRun { Id = id, State = state, StartedAt = Now.AddDays(-365).AddHours(id) });
        }
    }

    [Fact]
    public async Task Interrupted_runs_are_closed_as_failed_and_finished_ones_left_alone()
    {
        AddRuns(2);
        _runs.Runs[1].State = SyncRunState.Running;

        await History.CloseInterruptedAsync();

        Assert.Equal(SyncRunState.Completed, _runs.Runs[0].State);
        Assert.Null(_runs.Runs[0].Message);
        Assert.Equal(SyncRunState.Failed, _runs.Runs[1].State);
        Assert.Equal(SyncHistory.InterruptedMessage, _runs.Runs[1].Message);
        // Nobody knows when it was cut off.
        Assert.Null(_runs.Runs[1].FinishedAt);
    }

    [Fact]
    public async Task Failing_to_close_interrupted_runs_does_not_stop_the_API_from_starting()
    {
        _runs.WriteFailure = new InvalidOperationException("Database trouble");

        await History.CloseInterruptedAsync();
    }

    [Fact]
    public async Task Only_the_newest_runs_are_kept_once_a_sync_ends()
    {
        AddRuns(SyncHistory.MaxRuns);

        var run = await History.StartAsync(SyncSource.Manual, year: null, Now);
        Assert.Equal(SyncHistory.MaxRuns + 1, _runs.Runs.Count);
        await History.FinishAsync(run, new SyncProgress { State = SyncState.Completed, FinishedAt = Now });

        Assert.Equal(SyncHistory.MaxRuns, _runs.Runs.Count);
        Assert.DoesNotContain(_runs.Runs, r => r.Id == 1);
        Assert.Contains(_runs.Runs, r => r.Id == run.Id);
    }

    [Fact]
    public async Task Long_messages_and_error_lists_are_cut_short()
    {
        var progress = new SyncProgress
        {
            State = SyncState.Failed,
            Message = new string('m', SyncRun.MaxMessageLength + 1),
            // The emoji sits exactly where the text is cut.
            Errors = [new string('e', SyncHistory.MaxErrorLength - 2) + "🚲🚲", .. Enumerable.Repeat("x", SyncHistory.MaxErrors)],
        };

        await History.FinishAsync(new SyncRun(), progress);

        var run = Assert.Single(_runs.Runs);
        Assert.Equal(new string('m', SyncRun.MaxMessageLength - 1) + "…", run.Message);
        Assert.Equal(SyncHistory.MaxErrors, run.Errors.Length);
        Assert.Equal(SyncHistory.MaxErrors + 1, run.ErrorCount);
        Assert.Equal(new string('e', SyncHistory.MaxErrorLength - 2) + "…", run.Errors[0]);
    }

    [Fact]
    public async Task Pages_go_from_the_newest_run_and_say_whether_there_are_more()
    {
        AddRuns(4);

        var first = await History.GetPageAsync(page: 1, pageSize: 2);
        var second = await History.GetPageAsync(page: 2, pageSize: 2);

        Assert.Equal([4L, 3L], first.Runs.Select(r => r.Id));
        Assert.True(first.HasMore);
        Assert.Equal([2L, 1L], second.Runs.Select(r => r.Id));
        Assert.False(second.HasMore);
    }

    [Fact]
    public async Task A_page_far_past_the_end_is_empty()
    {
        AddRuns(1);

        var page = await History.GetPageAsync(int.MaxValue, SyncHistory.MaxPageSize);

        Assert.Empty(page.Runs);
        Assert.False(page.HasMore);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, SyncHistory.MaxPageSize + 1)]
    public async Task Pages_that_cannot_exist_are_refused(int page, int pageSize) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => History.GetPageAsync(page, pageSize));
}
