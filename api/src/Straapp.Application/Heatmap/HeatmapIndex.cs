using System.Collections.Concurrent;
using Straapp.Domain.Activities;

namespace Straapp.Application.Heatmap;

/// <summary>
/// The routes one filter picks, with everything that has to be counted over all of them: the heat of
/// every segment, the totals and the visited squares. Tiles are cut from it, so what a tile shows
/// never depends on which part of the map is in view.
/// </summary>
public sealed class HeatmapIndex
{
    /// <summary>Heat colours come in this many steps; each step is drawn as one line.</summary>
    public const int HeatSteps = 12;

    private readonly ConcurrentDictionary<int, Lazy<VisitedSquares>> _squares = new();
    private readonly byte[] _heat;
    private readonly long[] _visitedCells;

    private HeatmapIndex(RouteSet set, IReadOnlyList<int> inRange, IReadOnlyList<int> routes, HeatGrid grid, byte[] heat)
    {
        Set = set;
        InRange = inRange;
        Routes = routes;
        Projection = grid.Projection;
        BusiestCount = grid.Max;
        // The counts themselves are only needed to work out the heat; keeping them would take most of the memory.
        _visitedCells = [.. grid.Visited];
        _heat = heat;
        IsIncluded = new bool[set.Routes.Count];
        foreach (var r in routes) IsIncluded[r] = true;
    }

    public RouteSet Set { get; }

    /// <summary>Indexes of the routes in the date range, whatever their sport and gear.</summary>
    public IReadOnlyList<int> InRange { get; }

    /// <summary>Indexes of the routes shown, oldest first.</summary>
    public IReadOnlyList<int> Routes { get; }

    /// <summary>For every route of the set: is it shown?</summary>
    public bool[] IsIncluded { get; }

    public MetreProjection Projection { get; }

    /// <summary>Activities through the busiest place: the hot end of the colour scale.</summary>
    public int BusiestCount { get; }

    public static HeatmapIndex Build(RouteSet set, HeatmapFilter filter, CancellationToken ct = default)
    {
        var inRange = Enumerable.Range(0, set.Routes.Count).Where(r => filter.IncludesDay(set.Routes[r].Date)).ToList();

        // A choice that isn't in this date range (e.g. a bike you didn't ride then) is ignored, not applied.
        var sportTypes = Present(filter.SportTypes, inRange.Select(r => set.Routes[r].SportType));
        var gearIds = Present(filter.GearIds, inRange.Select(r => set.Routes[r].GearId));
        var routes = inRange
            .Where(r => (sportTypes.Count == 0 || sportTypes.Contains(set.Routes[r].SportType))
                && (gearIds.Count == 0 || gearIds.Contains(set.Routes[r].GearId)))
            .ToList();

        var grid = HeatGrid.Build(set, routes, ct);
        return new HeatmapIndex(set, inRange, routes, grid, HeatOf(set, routes, grid, ct));
    }

    /// <summary>The heat step (0 to <see cref="HeatSteps"/> - 1) of the segment starting at a point.</summary>
    public int HeatAt(int point) => _heat[point];

    /// <summary>
    /// 0 (visited once) to 1 (the most visited place), on a log scale: the street outside your door
    /// shouldn't wash every other road out to the same cold colour.
    /// </summary>
    public static double HeatFraction(int count, int max) =>
        max <= 1 || count <= 1 ? 0 : Math.Min(1, Math.Log(count) / Math.Log(max));

    /// <summary>The squares of a map zoom the shown routes pass through.</summary>
    public VisitedSquares Squares(int zoom) =>
        _squares.GetOrAdd(zoom, z => new Lazy<VisitedSquares>(() => VisitedSquares.Build(Set, Routes, z))).Value;

    /// <summary>Columns and rows of the heat cells in a box that count as visited: the ones passed through and those around them.</summary>
    public IReadOnlyList<int> CellsIn(double south, double west, double north, double east)
    {
        int x0 = HeatGrid.CellOf(west * Projection.Kx), x1 = HeatGrid.CellOf(east * Projection.Kx);
        int y0 = HeatGrid.CellOf(south * Projection.Ky), y1 = HeatGrid.CellOf(north * Projection.Ky);
        var found = new HashSet<long>();
        foreach (var key in _visitedCells)
        {
            var (cx, cy) = HeatGrid.CellOf(key);
            for (var x = Math.Max(x0, cx - 1); x <= Math.Min(x1, cx + 1); x++)
            {
                for (var y = Math.Max(y0, cy - 1); y <= Math.Min(y1, cy + 1); y++) found.Add(HeatGrid.Key(x, y));
            }
        }

        var cells = new List<int>(found.Count * 2);
        foreach (var key in found)
        {
            var (cx, cy) = HeatGrid.CellOf(key);
            cells.Add(cx);
            cells.Add(cy);
        }
        return cells;
    }

    private static HashSet<string?> Present(IReadOnlyList<string>? chosen, IEnumerable<string?> present)
    {
        var known = present.ToHashSet();
        return (chosen ?? []).Where(known.Contains).ToHashSet<string?>();
    }

    /// <summary>A segment takes the heat at its middle.</summary>
    private static byte[] HeatOf(RouteSet set, List<int> routes, HeatGrid grid, CancellationToken ct)
    {
        var steps = new byte[grid.Max + 1];
        for (var count = 0; count < steps.Length; count++)
        {
            steps[count] = (byte)Math.Floor(HeatFraction(count, grid.Max) * (HeatSteps - 1) + 0.5);
        }

        var heat = new byte[set.LatE5.Length];
        foreach (var route in routes)
        {
            ct.ThrowIfCancellationRequested();
            var last = set.Routes[route].First + set.Routes[route].Count - 1;
            for (var i = set.Routes[route].First; i < last; i++)
            {
                heat[i] = steps[grid.CountAt((set.Lat(i) + set.Lat(i + 1)) / 2, (set.Lng(i) + set.Lng(i + 1)) / 2)];
            }
        }
        return heat;
    }
}
