using Microsoft.Extensions.Logging;
using Straapp.Application.Abstractions;
using Straapp.Domain.Sync;

namespace Straapp.Application.Sync;

/// <summary>One page of past syncs, newest first.</summary>
public sealed record SyncHistoryPage(IReadOnlyList<SyncRun> Runs, bool HasMore);

/// <summary>
/// Keeps a record of every sync in the database, so it survives a restart. Recording never gets in the
/// way of the sync itself: when it fails, that is logged and nothing is thrown.
/// </summary>
public sealed class SyncHistory(ISyncRunRepository runs, TimeProvider time, ILogger<SyncHistory> logger)
{
    /// <summary>Older runs are deleted when a sync ends.</summary>
    public const int MaxRuns = 200;
    public const int MaxErrors = 100;
    public const int MaxErrorLength = 500;
    public const int MaxPageSize = 100;

    public const string InterruptedMessage =
        "Interrupted: the API stopped before the sync could finish. Stored activities are kept; run it again to continue.";

    /// <summary>Short enough to fit in the time the API gets to shut down.</summary>
    private static readonly TimeSpan SaveTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Records that a sync started. Pass the returned run to <see cref="FinishAsync"/>.</summary>
    public async Task<SyncRun> StartAsync(SyncSource source, int? year, DateTimeOffset startedAt)
    {
        var run = new SyncRun { State = SyncRunState.Running, Source = source, Year = year, StartedAt = startedAt };
        await TryAsync("record the start of a sync", ct => runs.SaveAsync(run, ct));
        return run;
    }

    /// <summary>
    /// Records how the sync ended and drops the oldest runs. Takes no cancellation token on purpose: a sync
    /// stopped by the API's shutdown must still be recorded.
    /// </summary>
    public async Task FinishAsync(SyncRun run, SyncProgress progress)
    {
        run.State = progress.State == SyncState.Completed ? SyncRunState.Completed : SyncRunState.Failed;
        run.FinishedAt = progress.FinishedAt;
        run.Total = progress.Total;
        run.Skipped = progress.Skipped;
        run.Synced = progress.Synced;
        run.ErrorCount = progress.Errors.Count;
        run.Message = progress.Message is { } message ? Shorten(message, SyncRun.MaxMessageLength) : null;
        run.Errors = [.. progress.Errors.Take(MaxErrors).Select(e => Shorten(e, MaxErrorLength))];

        await TryAsync("record the end of a sync", ct => runs.SaveAsync(run, ct));
        await TryAsync("delete old sync runs", ct => runs.DeleteOldestAsync(MaxRuns, ct));
    }

    /// <summary>
    /// Marks runs that never got to record their end (the API was killed) as failed. Only call this at
    /// start-up, before a sync can start.
    /// </summary>
    public Task CloseInterruptedAsync() => TryAsync("close interrupted sync runs", async ct =>
    {
        var closed = await runs.FailRunningAsync(InterruptedMessage, ct);
        if (closed > 0) logger.LogWarning("Marked {Count} interrupted sync runs as failed", closed);
    });

    /// <param name="page">From 1.</param>
    /// <param name="pageSize">From 1 to <see cref="MaxPageSize"/>.</param>
    public async Task<SyncHistoryPage> GetPageAsync(int page, int pageSize, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, MaxPageSize);

        var skip = (int)Math.Min((page - 1L) * pageSize, int.MaxValue);
        // One extra tells whether there is another page.
        var found = await runs.GetPageAsync(skip, pageSize + 1, ct);
        return new SyncHistoryPage([.. found.Take(pageSize)], found.Count > pageSize);
    }

    private async Task TryAsync(string what, Func<CancellationToken, Task> action)
    {
        try
        {
            using var timeout = new CancellationTokenSource(SaveTimeout, time);
            await action(timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not {Action}", what);
        }
    }

    private static string Shorten(string text, int maxLength)
    {
        if (text.Length <= maxLength) return text;
        var end = maxLength - 1;
        // Half an emoji can't be stored.
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end] + "…";
    }
}
