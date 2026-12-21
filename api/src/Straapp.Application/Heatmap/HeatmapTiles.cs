using System.Buffers;
using System.Globalization;
using System.Text;
using Straapp.Domain.Activities;

namespace Straapp.Application.Heatmap;

/// <summary>What the lines of a tile are grouped, and so coloured, by.</summary>
public enum HeatmapGrouping
{
    /// <summary>How many activities went through there.</summary>
    Heat,
    /// <summary>Everything in one group.</summary>
    None,
    Sport,
    Gear,
}

/// <param name="Groups">In drawing order: later ones go on top.</param>
public sealed record HeatmapTile(IReadOnlyList<HeatmapLines> Groups);

/// <param name="Key">The heat step, the sport group, or the gear id ("" for none); "all" without grouping.</param>
/// <param name="Lines">Google-encoded polylines, made of the stored points.</param>
public sealed record HeatmapLines(string Key, IReadOnlyList<string> Lines);

/// <summary>
/// Cuts one map tile out of a <see cref="HeatmapIndex"/>, to be drawn <see cref="Size"/> pixels wide.
/// Nothing is left out that would be seen: stored points closer together than a pixel are merged, and
/// a stretch is skipped only when every pixel along it already has a line at least as hot (or of the same
/// group). So a street ridden a thousand times is sent about once, while from about zoom 16 a pixel is
/// smaller than the stored precision and the route is sent point by point.
/// </summary>
public static class HeatmapTiles
{
    public const int MaxZoom = 22;

    /// <summary>Pixels along each side of a tile.</summary>
    public const int Size = 512;

    /// <summary>
    /// Pixels around the tile that count as part of it, so the edge of a thick line that runs just outside is still
    /// drawn here and lines go on unbroken in the next tile.
    /// </summary>
    public const int Margin = 8;

    private const int Side = Size + 2 * Margin;

    public static HeatmapTile Render(HeatmapIndex index, int z, int x, int y, HeatmapGrouping grouping, CancellationToken ct = default)
    {
        var groups = GroupsFor(index, grouping);
        var view = new TileView(index.Set, z, x, y);
        var segments = Collect(index, view, groups, ct);

        // Pooled, as a map asks for dozens of tiles in a row.
        var pixels = ArrayPool<bool>.Shared.Rent(Side * Side);
        try
        {
            var covered = pixels.AsMemory(0, Side * Side);
            covered.Span.Clear();
            // Heat: the hottest first, and what it covers needn't be drawn again in a colder colour underneath.
            // Other groups each cover only themselves, as they are drawn see-through.
            var result = new List<HeatmapLines>();
            for (var g = groups.Keys.Count - 1; g >= 0; g--)
            {
                ct.ThrowIfCancellationRequested();
                if (grouping != HeatmapGrouping.Heat) covered.Span.Clear();
                var lines = Encode(index.Set, segments[g].Where(s => view.Clip(s) is { } line && Cover(covered.Span, line)));
                if (lines.Count > 0) result.Add(new HeatmapLines(groups.Keys[g], lines));
            }
            result.Reverse();
            return new HeatmapTile(result);
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(pixels);
        }
    }

    /// <summary>The groups in drawing order, and which one each route is in (null when it differs along the route).</summary>
    private static (IReadOnlyList<string> Keys, int[]? OfRoute) GroupsFor(HeatmapIndex index, HeatmapGrouping grouping)
    {
        var routes = index.Set.Routes;
        switch (grouping)
        {
            case HeatmapGrouping.Heat:
                return (Enumerable.Range(0, HeatmapIndex.HeatSteps).Select(s => s.ToString(CultureInfo.InvariantCulture)).ToList(), null);
            case HeatmapGrouping.Sport:
                return ByRoute(r => SportKey(routes[r].Sport));
            case HeatmapGrouping.Gear:
                return ByRoute(r => routes[r].GearId ?? "");
            default:
                return ByRoute(_ => "all");
        }

        // The biggest group first, so the rarer ones stay visible on top. Counted over everything shown, not over this tile.
        (IReadOnlyList<string>, int[]) ByRoute(Func<int, string> keyOf)
        {
            var keys = index.Routes.CountBy(keyOf).OrderByDescending(g => g.Value).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).ToList();
            var places = keys.Select((key, i) => (key, i)).ToDictionary(k => k.key, k => k.i);
            var ofRoute = new int[routes.Count];
            foreach (var r in index.Routes) ofRoute[r] = places[keyOf(r)];
            return (keys, ofRoute);
        }
    }

    /// <summary>The name the web app knows a sport group by.</summary>
    private static string SportKey(SportGroup sport) => sport.ToString().ToLowerInvariant();

    /// <summary>Every segment that crosses the tile, per group, with points that fall on the same pixel merged.</summary>
    private static List<Segment>[] Collect(
        HeatmapIndex index, TileView view, (IReadOnlyList<string> Keys, int[]? OfRoute) groups, CancellationToken ct)
    {
        var set = index.Set;
        var found = Enumerable.Range(0, groups.Keys.Count).Select(_ => new List<Segment>()).ToArray();
        var chunks = set.Chunks;
        for (var c = 0; c < chunks.Count; c++)
        {
            if ((c & 1023) == 0) ct.ThrowIfCancellationRequested();
            var chunk = chunks[c];
            if (!index.IsIncluded[chunk.Route] || !view.Touches(chunk)) continue;

            var from = chunk.From;
            var (fromX, fromY) = view.Pixel(from);
            // Of the segments merged into one, the hottest counts: it would be drawn on top.
            var heat = 0;
            for (var to = from + 1; to <= chunk.To; to++)
            {
                heat = Math.Max(heat, index.HeatAt(to - 1));
                var (toX, toY) = view.Pixel(to);
                if (to < chunk.To && Math.Floor(toX) == Math.Floor(fromX) && Math.Floor(toY) == Math.Floor(fromY)) continue;

                var segment = new Segment(from, to);
                if (view.Clip(segment) is not null) found[groups.OfRoute?[chunk.Route] ?? heat].Add(segment);
                (from, fromX, fromY, heat) = (to, toX, toY, 0);
            }
        }
        return found;
    }

    /// <summary>Marks the pixels along a line; false when there was one on all of them already.</summary>
    private static bool Cover(Span<bool> covered, PixelLine s)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(s.X1 - s.X0), Math.Abs(s.Y1 - s.Y0))));
        var isNew = false;
        for (var i = 0; i <= steps; i++)
        {
            var px = Math.Clamp((int)(s.X0 + (s.X1 - s.X0) * i / steps) + Margin, 0, Side - 1);
            var py = Math.Clamp((int)(s.Y0 + (s.Y1 - s.Y0) * i / steps) + Margin, 0, Side - 1);
            ref var pixel = ref covered[py * Side + px];
            isNew |= !pixel;
            pixel = true;
        }
        return isNew;
    }

    /// <summary>Joins segments that follow on from each other into one polyline each.</summary>
    private static List<string> Encode(RouteSet set, IEnumerable<Segment> segments)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        var end = -1;
        foreach (var s in segments)
        {
            if (s.From != end)
            {
                if (line.Length > 0) lines.Add(line.ToString());
                line.Clear();
                EncodedPolyline.Append(line, set.LatE5[s.From], set.LngE5[s.From]);
            }
            EncodedPolyline.Append(line, set.LatE5[s.To] - set.LatE5[s.From], set.LngE5[s.To] - set.LngE5[s.From]);
            end = s.To;
        }
        if (line.Length > 0) lines.Add(line.ToString());
        return lines;
    }

    /// <summary>A straight line between two points of a route, by their index in the set.</summary>
    private readonly record struct Segment(int From, int To);

    /// <summary>In pixels from the tile's corner.</summary>
    private readonly record struct PixelLine(double X0, double Y0, double X1, double Y1);

    /// <summary>The set's points as seen from one tile.</summary>
    private sealed class TileView
    {
        private readonly RouteSet _set;
        private readonly double _left, _top, _unitsPerPixel, _minX, _minY, _maxX, _maxY;

        public TileView(RouteSet set, int z, int x, int y)
        {
            _set = set;
            var side = Math.Pow(2, 32 - z);
            _unitsPerPixel = side / Size;
            (_left, _top) = (x * side, y * side);
            var margin = Margin * _unitsPerPixel;
            (_minX, _minY, _maxX, _maxY) = (_left - margin, _top - margin, _left + side + margin, _top + side + margin);
        }

        public (double X, double Y) Pixel(int point) =>
            ((_set.WorldX[point] - _left) / _unitsPerPixel, (_set.WorldY[point] - _top) / _unitsPerPixel);

        public bool Touches(RouteSet.Chunk c) => c.MinX <= _maxX && c.MaxX >= _minX && c.MinY <= _maxY && c.MaxY >= _minY;

        /// <summary>
        /// The part of a segment within the tile; null when it misses the tile (Liang–Barsky). Both ends may be
        /// far outside and it still crosses.
        /// </summary>
        public PixelLine? Clip(Segment segment)
        {
            const double min = -Margin, max = Size + Margin;
            var (x0, y0) = Pixel(segment.From);
            var (x1, y1) = Pixel(segment.To);
            double dx = x1 - x0, dy = y1 - y0, enter = 0, leave = 1;
            return Cut(-dx, x0 - min) && Cut(dx, max - x0) && Cut(-dy, y0 - min) && Cut(dy, max - y0)
                ? new PixelLine(x0 + enter * dx, y0 + enter * dy, x0 + leave * dx, y0 + leave * dy)
                : null;

            bool Cut(double direction, double distance)
            {
                if (direction == 0) return distance >= 0;
                var t = distance / direction;
                if (direction < 0) enter = Math.Max(enter, t);
                else leave = Math.Min(leave, t);
                return enter <= leave;
            }
        }
    }
}
