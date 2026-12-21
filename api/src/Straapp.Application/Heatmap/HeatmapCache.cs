namespace Straapp.Application.Heatmap;

/// <summary>
/// Keeps the decoded routes and the latest filters' indexes in memory, as every tile of a map needs the
/// same one. Kept per athlete, never shared between them, and dropped once nobody has looked for a while.
/// </summary>
public sealed class HeatmapCache : IDisposable
{
    public static readonly TimeSpan Idle = TimeSpan.FromMinutes(10);

    /// <summary>Filters kept per athlete: enough to go back and forth between a few.</summary>
    private const int MaxFilters = 4;
    private const int MaxAthletes = 3;

    private readonly Lock _lock = new();
    private readonly Dictionary<long, AthleteRoutes> _athletes = [];
    private readonly ITimer _idleTimer;
    private long _uses;

    public HeatmapCache(TimeProvider time) =>
        _idleTimer = time.CreateTimer(_ => Clear(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    /// <param name="version">
    /// The version the caller already has data of; while it is still here, it is used without asking the database.
    /// Null to be sure to get the latest.
    /// </param>
    /// <param name="currentVersion">Reads the version of the stored activities.</param>
    /// <param name="load">Loads every route of the athlete, as the given version.</param>
    public async Task<HeatmapIndex> GetAsync(
        long athleteId, HeatmapFilter filter, string? version,
        Func<CancellationToken, Task<string>> currentVersion, Func<string, CancellationToken, Task<RouteSet>> load,
        CancellationToken ct = default)
    {
        var athlete = Use(athleteId);
        // One at a time: a map asks for a dozen tiles at once, and one of them does the work for all.
        await athlete.Gate.WaitAsync(ct);
        try
        {
            if (athlete.Routes is null || athlete.Routes.Version != version)
            {
                var current = await currentVersion(ct);
                if (athlete.Routes?.Version != current)
                {
                    athlete.Indexes.Clear();
                    athlete.Routes = null;
                    athlete.Routes = await load(current, ct);
                }
            }

            var at = athlete.Indexes.FindIndex(i => i.Key == filter.Key);
            var entry = at >= 0 ? athlete.Indexes[at] : (filter.Key, HeatmapIndex.Build(athlete.Routes, filter, ct));
            if (at >= 0) athlete.Indexes.RemoveAt(at);
            else if (athlete.Indexes.Count == MaxFilters) athlete.Indexes.RemoveAt(0);
            // The last used goes last.
            athlete.Indexes.Add(entry);
            return entry.Item2;
        }
        finally
        {
            athlete.Gate.Release();
        }
    }

    public void Dispose() => _idleTimer.Dispose();

    private AthleteRoutes Use(long athleteId)
    {
        lock (_lock)
        {
            if (!_athletes.TryGetValue(athleteId, out var athlete))
            {
                if (_athletes.Count == MaxAthletes) _athletes.Remove(_athletes.MinBy(a => a.Value.LastUse).Key);
                _athletes[athleteId] = athlete = new AthleteRoutes();
            }
            athlete.LastUse = ++_uses;
            _idleTimer.Change(Idle, Timeout.InfiniteTimeSpan);
            return athlete;
        }
    }

    private void Clear()
    {
        lock (_lock) _athletes.Clear();
    }

    private sealed class AthleteRoutes
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public RouteSet? Routes { get; set; }
        public List<(string Key, HeatmapIndex Index)> Indexes { get; } = [];
        public long LastUse { get; set; }
    }
}
