using System.Runtime.InteropServices;

namespace Straapp.Application.Heatmap;

/// <summary>Which ends of an activity count towards the frequent spots.</summary>
public enum SpotKind
{
    Start,
    Finish,
    Both,
}

/// <summary>A place many activities start or finish at.</summary>
public sealed record Spot(double Lat, double Lng, int Starts, int Finishes);

public static class FrequentSpots
{
    /// <summary>
    /// Places where at least <paramref name="minCount"/> activities start and/or finish, within about
    /// <paramref name="radiusM"/> of each other. Busiest first: a grid of cells that size, then greedily
    /// the busiest 3×3 block of cells not yet taken by a busier spot.
    /// </summary>
    public static IReadOnlyList<Spot> Find(HeatmapIndex index, SpotKind kind, double radiusM, int minCount)
    {
        var (kx, ky) = index.Projection;
        var set = index.Set;
        var cells = new Dictionary<long, Tally>();
        // In the order they were first used, which decides between equally busy ones.
        var order = new List<long>();
        foreach (var r in index.Routes)
        {
            var route = set.Routes[r];
            if (kind != SpotKind.Finish) Add(route.First, new Tally(0, 0, 1, 0));
            if (kind != SpotKind.Start) Add(route.First + route.Count - 1, new Tally(0, 0, 0, 1));
        }

        var ranked = order
            .Select(key => (Key: key, Block: Block(key).Sum(k => cells.GetValueOrDefault(k).Count)))
            .Where(c => c.Block >= minCount)
            .OrderByDescending(c => c.Block);

        var taken = new HashSet<long>();
        var spots = new List<Spot>();
        foreach (var (key, _) in ranked)
        {
            if (taken.Contains(key)) continue;
            var block = Block(key).Where(k => cells.ContainsKey(k) && !taken.Contains(k)).ToList();
            var sum = block.Aggregate(default(Tally), (s, k) => s.Plus(cells[k]));
            if (sum.Count < minCount) continue;
            taken.UnionWith(block);
            spots.Add(new Spot(sum.Y / sum.Count / ky, sum.X / sum.Count / kx, sum.Starts, sum.Finishes));
        }
        return spots;

        void Add(int point, Tally end)
        {
            double x = set.Lng(point) * kx, y = set.Lat(point) * ky;
            var key = HeatGrid.Key((int)Math.Floor(x / radiusM), (int)Math.Floor(y / radiusM));
            ref var cell = ref CollectionsMarshal.GetValueRefOrAddDefault(cells, key, out var known);
            if (!known) order.Add(key);
            cell = cell.Plus(end with { X = x, Y = y });
        }
    }

    private static IEnumerable<long> Block(long key)
    {
        var (cx, cy) = HeatGrid.CellOf(key);
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++) yield return HeatGrid.Key(cx + dx, cy + dy);
        }
    }

    private readonly record struct Tally(double X, double Y, int Starts, int Finishes)
    {
        public int Count => Starts + Finishes;

        public Tally Plus(Tally other) => new(X + other.X, Y + other.Y, Starts + other.Starts, Finishes + other.Finishes);
    }
}
