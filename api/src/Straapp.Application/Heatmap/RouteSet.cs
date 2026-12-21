using Straapp.Application.Abstractions;
using Straapp.Domain.Activities;

namespace Straapp.Application.Heatmap;

/// <summary>One activity in a <see cref="RouteSet"/>.</summary>
/// <param name="First">Index of its first point in the set's arrays.</param>
/// <param name="Count">Number of points, at least two.</param>
public sealed record HeatmapRoute(
    long Id, string Name, string SportType, SportGroup Sport, DateOnly Date, double Distance, string? GearId, int First, int Count);

/// <summary>
/// Every route of one athlete, decoded. The points of all routes lie end to end in a few flat arrays:
/// millions of them take tens of megabytes, and reading them in order is quick.
/// </summary>
public sealed class RouteSet
{
    /// <summary>Segments per <see cref="Chunk"/>.</summary>
    private const int ChunkSegments = 64;

    private RouteSet(string version, IReadOnlyList<HeatmapRoute> routes, int points)
    {
        Version = version;
        Routes = routes;
        LatE5 = new int[points];
        LngE5 = new int[points];
        WorldX = new uint[points];
        WorldY = new uint[points];
    }

    /// <summary>Changes whenever the stored activities do.</summary>
    public string Version { get; }

    /// <summary>Oldest first; only routes with at least two points.</summary>
    public IReadOnlyList<HeatmapRoute> Routes { get; }

    /// <summary>The stored coordinates, in 1e-5 degrees.</summary>
    public int[] LatE5 { get; }
    public int[] LngE5 { get; }

    /// <summary>The same points on the web map, whose sides are 2^32 long.</summary>
    public uint[] WorldX { get; }
    public uint[] WorldY { get; }

    /// <summary>Consecutive stretches of the routes with the box each lies in, to skip whatever is far from a tile.</summary>
    public IReadOnlyList<Chunk> Chunks { get; private set; } = [];

    public double Lat(int point) => LatE5[point] / 1e5;
    public double Lng(int point) => LngE5[point] / 1e5;

    public static RouteSet Create(string version, IReadOnlyList<ActivityRoute> rows, CancellationToken ct = default)
    {
        var routes = new List<HeatmapRoute>(rows.Count);
        var polylines = new List<string>(rows.Count);
        var points = 0;
        foreach (var r in rows)
        {
            var count = EncodedPolyline.CountPoints(r.Polyline);
            if (count < 2) continue;
            routes.Add(new HeatmapRoute(
                r.Id, r.Name, SportGroups.TypeOf(r.SportType, r.Type), SportGroups.Of(r.SportType, r.Type),
                r.Date, r.Distance, string.IsNullOrEmpty(r.GearId) ? null : r.GearId, points, count));
            polylines.Add(r.Polyline);
            points += count;
        }

        var set = new RouteSet(version, routes, points);
        for (var i = 0; i < routes.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var (first, count) = (routes[i].First, routes[i].Count);
            EncodedPolyline.Decode(polylines[i], set.LatE5.AsSpan(first, count), set.LngE5.AsSpan(first, count));
        }
        for (var i = 0; i < points; i++)
        {
            (set.WorldX[i], set.WorldY[i]) = WebMercator.ToWorld(set.Lat(i), set.Lng(i));
        }
        set.Chunks = set.CutIntoChunks();
        return set;
    }

    private List<Chunk> CutIntoChunks()
    {
        var chunks = new List<Chunk>(WorldX.Length / ChunkSegments + Routes.Count);
        for (var r = 0; r < Routes.Count; r++)
        {
            var last = Routes[r].First + Routes[r].Count - 1;
            for (var from = Routes[r].First; from < last; from += ChunkSegments)
            {
                var to = Math.Min(last, from + ChunkSegments);
                uint minX = uint.MaxValue, minY = uint.MaxValue, maxX = 0, maxY = 0;
                for (var i = from; i <= to; i++)
                {
                    minX = Math.Min(minX, WorldX[i]);
                    maxX = Math.Max(maxX, WorldX[i]);
                    minY = Math.Min(minY, WorldY[i]);
                    maxY = Math.Max(maxY, WorldY[i]);
                }
                chunks.Add(new Chunk(r, from, to, minX, minY, maxX, maxY));
            }
        }
        return chunks;
    }

    /// <param name="Route">Index into <see cref="Routes"/>.</param>
    /// <param name="From">Its first point; the next chunk of the route starts at <paramref name="To"/>.</param>
    public readonly record struct Chunk(int Route, int From, int To, uint MinX, uint MinY, uint MaxX, uint MaxY);
}
