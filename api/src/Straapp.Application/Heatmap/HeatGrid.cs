using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Straapp.Application.Heatmap;

/// <summary>A flat projection in metres, accurate enough for cells tens of metres wide around one latitude.</summary>
public readonly record struct MetreProjection(double Kx, double Ky)
{
    public const double MetresPerDegree = 111_320;
    public const double MetresPerDegreeLat = 110_540;

    public static MetreProjection At(double lat) => new(MetresPerDegree * Math.Cos(lat * Math.PI / 180), MetresPerDegreeLat);

    /// <summary>Around the middle one of the latitudes the routes start at.</summary>
    public static MetreProjection For(RouteSet set, IReadOnlyList<int> routes)
    {
        if (routes.Count == 0) return At(0);
        var lats = routes.Select(r => set.Lat(set.Routes[r].First)).ToArray();
        Array.Sort(lats);
        return At(lats[lats.Length / 2]);
    }
}

/// <summary>
/// Counts, for every cell the routes pass through, how many different activities went through it.
/// Once per activity: riding up and down a street in one ride counts once. Reading takes the busiest
/// of the 3×3 cells around a point, so GPS drift between two neighbouring cells doesn't halve a road.
/// </summary>
public sealed class HeatGrid
{
    /// <summary>
    /// Edge of a cell, metres: about a road's width plus GPS error, so two passes along the same
    /// street land in the same (or a neighbouring) cell.
    /// </summary>
    public const double CellM = 25;

    /// <summary>Segments longer than this are GPS glitches or ferries, not ground covered: drawn, not counted.</summary>
    private const double MaxCountedSegmentM = 20_000;

    private const int KeyBits = 22;
    private const int KeyOffset = 1 << (KeyBits - 1);

    private readonly Dictionary<long, Cell> _cells = [];

    private HeatGrid(MetreProjection projection) => Projection = projection;

    public MetreProjection Projection { get; }

    /// <summary>The highest count anywhere.</summary>
    public int Max { get; private set; }

    /// <summary>The cells passed through, as packed by <see cref="Key"/>.</summary>
    public IReadOnlyCollection<long> Visited => _cells.Keys;

    public static HeatGrid Build(RouteSet set, IReadOnlyList<int> routes, CancellationToken ct = default)
    {
        var grid = new HeatGrid(MetreProjection.For(set, routes));
        foreach (var route in routes)
        {
            ct.ThrowIfCancellationRequested();
            grid.Add(set, route);
        }
        return grid;
    }

    /// <summary>How many different activities passed through the cell at this point, or the busiest cell next to it.</summary>
    public int CountAt(double lat, double lng)
    {
        var cx = CellOf(lng * Projection.Kx);
        var cy = CellOf(lat * Projection.Ky);
        // Busy roads are asked about over and over (that's what makes them busy): the cell remembers its answer.
        ref var cell = ref CollectionsMarshal.GetValueRefOrNullRef(_cells, Key(cx, cy));
        if (Unsafe.IsNullRef(ref cell)) return BusiestAround(cx, cy);
        if (cell.Busiest == 0) cell.Busiest = BusiestAround(cx, cy);
        return cell.Busiest;
    }

    private int BusiestAround(int cx, int cy)
    {
        var busiest = 0;
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                busiest = Math.Max(busiest, _cells.GetValueOrDefault(Key(cx + dx, cy + dy)).Count);
            }
        }
        return busiest;
    }

    /// <summary>
    /// A cell's column and row in one number: 22 bits each, enough for 10 m cells all around the world.
    /// Not 32 bits each: a long's hash folds its halves together, and then neighbouring cells all collide.
    /// </summary>
    public static long Key(int cx, int cy) => ((long)(cx + KeyOffset) << KeyBits) | (uint)(cy + KeyOffset);

    public static (int Cx, int Cy) CellOf(long key) =>
        ((int)(key >> KeyBits) - KeyOffset, (int)(key & ((1 << KeyBits) - 1)) - KeyOffset);

    public static int CellOf(double metres) => (int)Math.Floor(metres / CellM);

    private void Add(RouteSet set, int route)
    {
        var (kx, ky) = Projection;
        var (first, end) = (set.Routes[route].First, set.Routes[route].First + set.Routes[route].Count);
        double px = set.Lng(first) * kx, py = set.Lat(first) * ky;
        var last = long.MinValue;
        Visit(px, py);

        for (var i = first + 1; i < end; i++)
        {
            double x = set.Lng(i) * kx, y = set.Lat(i) * ky;
            // Summary polylines leave long gaps on straight roads: fill them in, a cell at a time.
            var length = Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
            var steps = length > MaxCountedSegmentM ? 1 : Math.Max(1, (int)Math.Ceiling(length / CellM));
            for (var s = 1; s <= steps; s++) Visit(px + (x - px) * s / steps, py + (y - py) * s / steps);
            (px, py) = (x, y);
        }

        void Visit(double x, double y)
        {
            var key = Key(CellOf(x), CellOf(y));
            if (key == last) return;
            last = key;
            ref var cell = ref CollectionsMarshal.GetValueRefOrAddDefault(_cells, key, out var known);
            if (known && cell.LastRoute == route) return;
            cell.Count++;
            cell.LastRoute = route;
            Max = Math.Max(Max, cell.Count);
        }
    }

    private struct Cell
    {
        public int Count;
        /// <summary>The last route counted here, so each counts once.</summary>
        public int LastRoute;
        /// <summary>The highest count here and in the cells around; 0 until asked for.</summary>
        public int Busiest;
    }
}
