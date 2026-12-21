namespace Straapp.Domain.Sync;

public enum SyncRunState
{
    Running,
    Completed,
    Failed,
}

/// <summary>What started a sync.</summary>
public enum SyncSource
{
    /// <summary>The API itself, on its schedule.</summary>
    Scheduled,
    /// <summary>Someone, from the Sync page or the API.</summary>
    Manual,
}

/// <summary>One sync of activities from Strava, kept as history.</summary>
public class SyncRun
{
    public const int MaxMessageLength = 1000;

    public long Id { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    /// <summary>
    /// Null while running, and also for a failed run that was cut off (the API was killed): nobody knows
    /// when that happened, nor how far it got, so its counts stay 0.
    /// </summary>
    public DateTimeOffset? FinishedAt { get; set; }
    public SyncRunState State { get; set; }
    public SyncSource Source { get; set; }
    /// <summary>Null when it covered the whole history.</summary>
    public int? Year { get; set; }

    // The counts are filled in when the run ends.

    /// <summary>Activities Strava had.</summary>
    public int Total { get; set; }
    /// <summary>Already in the database, so not fetched again.</summary>
    public int Skipped { get; set; }
    public int Synced { get; set; }
    /// <summary>All activities that failed, even if <see cref="Errors"/> had to be cut short.</summary>
    public int ErrorCount { get; set; }

    /// <summary>How it ended, at most <see cref="MaxMessageLength"/> characters.</summary>
    public string? Message { get; set; }
    /// <summary>One line per activity that could not be fetched; only the first ones when there are many.</summary>
    public string[] Errors { get; set; } = [];
}
