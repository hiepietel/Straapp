namespace Straapp.Application.Heatmap;

/// <summary>A square block of map squares: its top-left one and how many along each side.</summary>
public sealed record SquareBlock(int X, int Y, int Size);

/// <summary>
/// The tiles of the standard web-map grid the routes pass through, as counted by squadrats.com and
/// VeloViewer: "squadrats" at zoom 14, "squadratinhos" at zoom 17.
/// </summary>
public sealed class VisitedSquares
{
    public const int MinZoom = 12;
    public const int MaxZoom = 18;

    /// <summary>How often (in squares) a route is sampled: finer than a square, so a route crossing one isn't missed.</summary>
    private const double StepSquares = 0.2;

    /// <summary>Segments longer than this many zoom-14 squares (~15 km) are GPS glitches or ferries: not ground covered.</summary>
    private const double MaxSegmentZ14Squares = 10;

    private const int KeyBits = 22;

    private readonly int _zoom;
    /// <summary>Sorted by row, then column.</summary>
    private readonly long[] _keys;

    private VisitedSquares(int zoom, long[] keys)
    {
        _zoom = zoom;
        _keys = keys;
        Largest = LargestBlock(keys);
    }

    public int Count => _keys.Length;

    /// <summary>The largest block of visited squares; null with none.</summary>
    public SquareBlock? Largest { get; }

    public static VisitedSquares Build(RouteSet set, IReadOnlyList<int> routes, int zoom)
    {
        var squares = new HashSet<long>();
        var maxSegment = MaxSegmentZ14Squares * Math.Pow(2, zoom - 14);
        foreach (var route in routes)
        {
            var (first, end) = (set.Routes[route].First, set.Routes[route].First + set.Routes[route].Count);
            var (px, py) = WebMercator.ToTile(set.Lat(first), set.Lng(first), zoom);
            squares.Add(Key(px, py));
            for (var i = first + 1; i < end; i++)
            {
                var (x, y) = WebMercator.ToTile(set.Lat(i), set.Lng(i), zoom);
                double dx = x - px, dy = y - py;
                var length = Math.Sqrt(dx * dx + dy * dy);
                if (length <= maxSegment)
                {
                    var steps = Math.Max(1, (int)Math.Ceiling(length / StepSquares));
                    for (var s = 1; s < steps; s++) squares.Add(Key(px + dx * s / steps, py + dy * s / steps));
                }
                squares.Add(Key(x, y));
                (px, py) = (x, y);
            }
        }

        var keys = squares.ToArray();
        Array.Sort(keys);
        return new VisitedSquares(zoom, keys);
    }

    /// <summary>
    /// The visited squares in a map tile, as runs along a row: column, row and length, one after another.
    /// Columns and rows count from the tile's corner; a square bigger than the tile starts before it.
    /// </summary>
    public IReadOnlyList<int> RunsIn(int z, int x, int y)
    {
        // The squares the tile covers; a tile smaller than a square lies in just one.
        var (x0, y0, side) = _zoom >= z
            ? ((long)x << (_zoom - z), (long)y << (_zoom - z), 1L << (_zoom - z))
            : (x >> (z - _zoom), (long)y >> (z - _zoom), 1L);

        var runs = new List<int>();
        var i = Array.BinarySearch(_keys, Key(x0, y0));
        if (i < 0) i = ~i;
        long previous = -2;
        for (; i < _keys.Length && Row(_keys[i]) < y0 + side; i++)
        {
            var column = Column(_keys[i]);
            if (column < x0 || column >= x0 + side) continue;
            if (_keys[i] == previous + 1)
            {
                runs[^1]++;
            }
            else
            {
                runs.Add((int)(column - x0));
                runs.Add((int)(Row(_keys[i]) - y0));
                runs.Add(1);
            }
            previous = _keys[i];
        }
        return runs;
    }

    /// <summary>
    /// The classic dynamic programme: a square ends a block one bigger than the smallest of those
    /// ending left, above and diagonally.
    /// </summary>
    private static SquareBlock? LargestBlock(long[] keys)
    {
        var sizes = new Dictionary<long, int>(keys.Length);
        SquareBlock? best = null;
        foreach (var key in keys)
        {
            var (x, y) = (Column(key), Row(key));
            var size = 1 + Math.Min(
                sizes.GetValueOrDefault(Key(x - 1, y)),
                Math.Min(sizes.GetValueOrDefault(Key(x, y - 1)), sizes.GetValueOrDefault(Key(x - 1, y - 1))));
            sizes[key] = size;
            if (best is null || size > best.Size) best = new SquareBlock((int)(x - size + 1), (int)(y - size + 1), size);
        }
        return best;
    }

    private static long Key(double x, double y) => Key((long)Math.Floor(x), (long)Math.Floor(y));
    // 22 bits for the column, not 32: a long's hash folds its halves together, and then neighbouring squares all collide.
    private static long Key(long x, long y) => (y << KeyBits) + x;
    private static long Column(long key) => key & ((1 << KeyBits) - 1);
    private static long Row(long key) => key >> KeyBits;
}
