using System.Text.Json;
using Straapp.Application.Abstractions;
using Straapp.Application.Heatmap;

namespace Straapp.UnitTests.Heatmap;

/// <summary>
/// The same activities and the same counts as the web app worked out itself before the API did the counting:
/// reference.json holds its results (see make-reference.mjs) for the whole history and for several filters.
/// </summary>
public class HeatmapReferenceTests
{
    private static readonly Reference Data = Load();

    public static TheoryData<int> Cases => new(Enumerable.Range(0, Data.Cases.Count));

    [Theory, MemberData(nameof(Cases))]
    public void The_same_activities_and_totals(int @case)
    {
        var (expected, index) = Get(@case);

        Assert.Equal(expected.Ids, index.Routes.Select(r => index.Set.Routes[r].Id));
        Assert.Equal(expected.Distance, index.Routes.Sum(r => index.Set.Routes[r].Distance), 6);
        var bounds = HeatmapBounds.Of(index);
        Assert.Equal(expected.Bounds, bounds is null ? null : [bounds.South, bounds.West, bounds.North, bounds.East]);
    }

    [Theory, MemberData(nameof(Cases))]
    public void The_same_count_and_colour_for_every_segment(int @case)
    {
        var (expected, index) = Get(@case);
        var grid = HeatGrid.Build(index.Set, index.Routes);

        Assert.Equal(expected.Busiest, index.BusiestCount);
        for (var i = 0; i < index.Routes.Count; i++)
        {
            var route = index.Set.Routes[index.Routes[i]];
            var segments = Enumerable.Range(route.First, route.Count - 1).ToList();
            Assert.Equal(
                expected.Counts[i],
                segments.Select(p => grid.CountAt(
                    (index.Set.Lat(p) + index.Set.Lat(p + 1)) / 2, (index.Set.Lng(p) + index.Set.Lng(p + 1)) / 2)));
            Assert.Equal(expected.Steps[i], segments.Select(index.HeatAt));
        }
    }

    [Theory, MemberData(nameof(Cases))]
    public void The_same_squares(int @case)
    {
        var (expected, index) = Get(@case);

        Assert.All(expected.Squares, s =>
        {
            Assert.Equal(s.Count, index.Squares(s.Zoom).Count);
            Assert.Equal(s.Largest, index.Squares(s.Zoom).Largest);
        });
    }

    [Theory, MemberData(nameof(Cases))]
    public void The_same_frequent_spots(int @case)
    {
        var (expected, index) = Get(@case);

        Assert.All(expected.Spots, s =>
        {
            var found = FrequentSpots.Find(index, Enum.Parse<SpotKind>(s.Kind, ignoreCase: true), s.RadiusM, s.MinCount);
            Assert.Equal(s.Found.Select(Rounded), found.Select(Rounded));
        });

        static Spot Rounded(Spot s) => s with { Lat = Math.Round(s.Lat, 9), Lng = Math.Round(s.Lng, 9) };
    }

    [Theory, MemberData(nameof(Cases))]
    public void The_same_activities_at_a_place(int @case)
    {
        var (expected, index) = Get(@case);

        Assert.All(expected.Near, n =>
            Assert.Equal(n.Ids, RoutesNear.Find(index, n.Lat, n.Lng, n.ToleranceM).Select(r => index.Set.Routes[r].Id)));
    }

    /// <summary>However far out: no route goes missing from the map, and none shows colder than it is.</summary>
    [Theory]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(15)]
    public void Every_route_is_on_the_tiles_at_least_as_hot_as_it_is(int z)
    {
        var (_, index) = Get(0);
        var tiles = new Dictionary<(int, int), IReadOnlyList<TileLine>>();
        foreach (var r in index.Routes)
        {
            var route = index.Set.Routes[r];
            for (var p = route.First; p < route.First + route.Count - 1; p++)
            {
                // Along the line as the map draws it, which only matters for the GPS glitch.
                var (fromX, fromY) = WebMercator.ToTile(index.Set.Lat(p), index.Set.Lng(p), z);
                var (toX, toY) = WebMercator.ToTile(index.Set.Lat(p + 1), index.Set.Lng(p + 1), z);
                foreach (var t in new[] { 0, 0.3, 0.5, 0.9 })
                {
                    var (x, y) = (fromX + t * (toX - fromX), fromY + t * (toY - fromY));
                    var key = ((int)x, (int)y);
                    if (!tiles.TryGetValue(key, out var lines)) tiles[key] = lines = TileLine.Of(HeatmapTiles.Render(index, z, key.Item1, key.Item2, HeatmapGrouping.Heat), z);

                    // Within a pixel and a half: half a pixel for the grid, one for merged points.
                    var heat = index.HeatAt(p);
                    Assert.Contains(lines, l => int.Parse(l.Key) >= heat && l.DistanceTo(x, y) * HeatmapTiles.Size <= 1.5);
                }
            }
        }
    }

    /// <summary>Zoomed in, the lines are the stored points themselves, each in its own colour.</summary>
    [Fact]
    public void Close_up_only_stored_segments_are_drawn_in_their_own_colour()
    {
        var (_, index) = Get(0);
        var stored = index.Routes.Select(r => index.Set.Routes[r])
            .SelectMany(r => Enumerable.Range(r.First, r.Count - 1))
            .Select(p => (index.Set.LatE5[p], index.Set.LngE5[p], index.Set.LatE5[p + 1], index.Set.LngE5[p + 1], index.HeatAt(p)))
            .ToHashSet();
        var (x, y) = WebMercator.ToTile(52.001, 0.001, 18);

        var lines = Enumerable.Range(-3, 7).SelectMany(dx => Enumerable.Range(-3, 7)
            .SelectMany(dy => TileLine.Of(HeatmapTiles.Render(index, 18, (int)x + dx, (int)y + dy, HeatmapGrouping.Heat), 18))).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, l => Assert.Contains((l.FromLat, l.FromLng, l.ToLat, l.ToLng, int.Parse(l.Key)), stored));
    }

    private static (ReferenceCase Expected, HeatmapIndex Index) Get(int @case)
    {
        var expected = Data.Cases[@case];
        var set = RouteSet.Create("v1", Data.Routes
            .Select(r => new ActivityRoute(r.Id, $"Route {r.Id}", r.SportType, null, r.Date, r.Distance, r.GearId, r.Polyline)).ToList());
        return (expected, HeatmapIndex.Build(set, expected.Filter));
    }

    private static Reference Load()
    {
        using var json = typeof(HeatmapReferenceTests).Assembly.GetManifestResourceStream("heatmap-reference.json")!;
        return JsonSerializer.Deserialize<Reference>(json, JsonSerializerOptions.Web)!;
    }

    private sealed record Reference(List<ReferenceRoute> Routes, List<ReferenceCase> Cases);

    private sealed record ReferenceRoute(long Id, string SportType, DateOnly Date, double Distance, string? GearId, string Polyline);

    private sealed record ReferenceCase(
        HeatmapFilter Filter, long[] Ids, double Distance, int Busiest, double[]? Bounds, int[][] Counts, int[][] Steps,
        List<ReferenceSquares> Squares, List<ReferenceSpots> Spots, List<ReferencePlace> Near);

    private sealed record ReferenceSquares(int Zoom, int Count, SquareBlock? Largest);

    private sealed record ReferenceSpots(string Kind, double RadiusM, int MinCount, List<Spot> Found);

    private sealed record ReferencePlace(double Lat, double Lng, double ToleranceM, long[] Ids);
}
