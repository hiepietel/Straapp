using Microsoft.Extensions.Options;
using Straapp.Application.Strava;

namespace Straapp.Application.Sync;

/// <summary>
/// Singleton deciding when the scheduled sync runs, so the API can also report when the next one is.
/// The background job asks <see cref="IsDue"/> every <see cref="CheckEvery"/> and calls
/// <see cref="MarkStarted"/> once a sync really started; if one was already running, it stays due.
/// </summary>
public sealed class SyncSchedule(IStravaAuthService auth, IOptions<SyncOptions> options, TimeProvider time)
{
    public static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private DateTimeOffset _lastCheck = time.GetUtcNow();
    private DateTimeOffset? _lastRun;

    public bool Enabled => options.Value.Enabled;

    public TimeSpan Interval => TimeSpan.FromHours(options.Value.IntervalHours);

    /// <summary>
    /// When the next scheduled sync is planned. Null when the schedule is off, or while nobody is logged
    /// in: the Strava session lives in memory, so there is nothing to sync with.
    /// </summary>
    public DateTimeOffset? NextRunAt
    {
        get
        {
            if (!Enabled || !auth.IsSignedIn) return null;
            lock (_lock)
            {
                // Nothing starts between two checks, so an overdue sync waits for the next one.
                var nextCheck = _lastCheck + CheckEvery;
                return _lastRun + Interval is { } due && due > nextCheck ? due : nextCheck;
            }
        }
    }

    /// <summary>Whether a scheduled sync should start now.</summary>
    public bool IsDue()
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            _lastCheck = now;
            return Enabled && auth.IsSignedIn && (_lastRun is not { } last || now - last >= Interval);
        }
    }

    public void MarkStarted()
    {
        lock (_lock) _lastRun = time.GetUtcNow();
    }
}
