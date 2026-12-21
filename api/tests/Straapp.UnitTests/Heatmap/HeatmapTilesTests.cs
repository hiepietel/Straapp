using System.Text;
using Straapp.Application.Abstractions;
using Straapp.Application.Heatmap;

namespace Straapp.UnitTests.Heatmap;

public class HeatmapTilesTests
{
    private const int Zoom = 14;
    private readonly List<ActivityRoute> _rows = [];

    /// <summary>A route through positions on the zoom-14 tile grid, relative to tile (8000, 5000).</summary>
    private void AddRoute(long id, string sportType, string? gearId, params (double X, double Y)[] tiles)
    {
        var line = new StringBuilder();
        int lastLat = 0, lastLng = 0;
        foreach (var (x, y) in tiles)
        {
            var n = Math.Pow(2, Zoom);
            var lat = (int)Math.Round(Math.Atan(Math.Sinh(Math.PI * (1 - 2 * (5000 + y) / n))) * 180 / Math.PI * 1e5);
            var lng = (int)Math.Round(((8000 + x) / n * 360 - 180) * 1e5);
            EncodedPolyline.Append(line, lat - lastLat, lng - lastLng);
            (lastLat, lastLng) = (lat, lng);
        }
        _rows.Add(new ActivityRoute(id, $"Route {id}", sportType, null, new DateOnly(2026, 5, 1), 1000, gearId, line.ToString()));
    }

    private HeatmapIndex Index(HeatmapFilter? filter = null) => HeatmapIndex.Build(RouteSet.Create("v1", _rows), filter ?? new());

    private static HeatmapTile Tile(HeatmapIndex index, int x, int y, HeatmapGrouping grouping = HeatmapGrouping.Heat) =>
        HeatmapTiles.Render(index, Zoom, 8000 + x, 5000 + y, grouping);

    [Fact]
    public void A_route_that_only_crosses_a_tile_is_in_it()
    {
        AddRoute(1, "Ride", null, (-0.5, 0.2), (1.5, 0.9));
        var index = Index();

        Assert.Single(TileLine.Of(Tile(index, 0, 0), Zoom));
        // Its box covers the tile below too, the line itself doesn't.
        Assert.Empty(Tile(index, 0, 1).Groups);
    }

    [Fact]
    public void A_corner_cut_by_a_diagonal_is_told_from_a_box_that_merely_overlaps()
    {
        AddRoute(1, "Ride", null, (-0.5, 1.4), (1.4, -0.5));
        AddRoute(2, "Ride", null, (3.5, 1.6), (5.6, 0.5));

        Assert.NotEmpty(Tile(Index(), 0, 0).Groups);
        Assert.Empty(Tile(Index(), 3, 0).Groups);
    }

    [Fact]
    public void A_line_over_a_border_is_whole_in_both_tiles()
    {
        AddRoute(1, "Ride", null, (0.5, 0.5), (1.5, 0.5));
        var index = Index();

        var left = Assert.Single(TileLine.Of(Tile(index, 0, 0), Zoom));
        var right = Assert.Single(TileLine.Of(Tile(index, 1, 0), Zoom));

        Assert.Equal(left, right);
        Assert.Empty(Tile(index, 2, 0).Groups);
    }

    [Fact]
    public void A_line_just_outside_is_included_so_its_edge_is_drawn()
    {
        const double pixel = 1.0 / HeatmapTiles.Size;
        AddRoute(1, "Ride", null, (0.2, -3 * pixel), (0.8, -3 * pixel));
        AddRoute(2, "Ride", null, (5.2, -20 * pixel), (5.8, -20 * pixel));

        Assert.NotEmpty(Tile(Index(), 0, 0).Groups);
        Assert.Empty(Tile(Index(), 5, 0).Groups);
    }

    [Fact]
    public void A_street_travelled_often_is_sent_once()
    {
        for (var i = 0; i < 50; i++) AddRoute(i, "Ride", null, (0.1, 0.5), (0.9, 0.5));
        AddRoute(99, "Ride", null, (0.1, 0.1), (0.9, 0.1));

        var tile = Tile(Index(), 0, 0);

        // Coldest first, so the busiest street is drawn on top.
        Assert.Equal(["0", "11"], tile.Groups.Select(g => g.Key));
        Assert.Equal(2, TileLine.Of(tile, Zoom).Count);
    }

    [Fact]
    public void Heat_is_the_same_whatever_is_in_the_tile()
    {
        // Three times down the first street, nine times down one far away: the tile with the first knows about the nine.
        for (var i = 0; i < 3; i++) AddRoute(i, "Ride", null, (0.1, 0.5), (0.9, 0.5));
        for (var i = 0; i < 9; i++) AddRoute(10 + i, "Ride", null, (7.1, 0.5), (7.9, 0.5));
        var index = Index();

        Assert.Equal(9, index.BusiestCount);
        Assert.Equal("6", Assert.Single(Tile(index, 0, 0).Groups).Key);
        Assert.Equal("11", Assert.Single(Tile(index, 7, 0).Groups).Key);
    }

    [Fact]
    public void Points_on_the_same_pixel_are_merged_and_a_tiny_route_still_shows()
    {
        AddRoute(1, "Ride", null, (0.1, 0.5), (0.1001, 0.5), (0.1002, 0.5), (0.5, 0.5));
        AddRoute(2, "Walk", null, (0.7, 0.70001), (0.7001, 0.7001), (0.7002, 0.7002));

        Assert.Equal(2, TileLine.Of(Tile(Index(), 0, 0), Zoom).Count);
    }

    [Fact]
    public void By_sport_the_biggest_group_goes_first_even_where_it_is_the_smaller_one()
    {
        AddRoute(1, "Ride", "b1", (0.1, 0.5), (0.9, 0.5));
        AddRoute(2, "GravelRide", "b2", (7.1, 0.5), (7.9, 0.5));
        AddRoute(3, "Ride", "b2", (7.1, 0.2), (7.9, 0.2));
        AddRoute(4, "Run", null, (0.1, 0.5), (0.9, 0.5));
        AddRoute(5, "Run", null, (0.1, 0.2), (0.9, 0.2));

        // Both on the same street: each keeps its line.
        Assert.Equal(["ride", "run"], Tile(Index(), 0, 0, HeatmapGrouping.Sport).Groups.Select(g => g.Key));
        Assert.Equal(["", "b1"], Tile(Index(), 0, 0, HeatmapGrouping.Gear).Groups.Select(g => g.Key));
        Assert.Equal(["all"], Tile(Index(), 0, 0, HeatmapGrouping.None).Groups.Select(g => g.Key));
    }

    [Fact]
    public void Filtered_out_routes_are_neither_drawn_nor_counted()
    {
        for (var i = 0; i < 5; i++) AddRoute(i, "Run", null, (0.1, 0.5), (0.9, 0.5));
        AddRoute(10, "Ride", "b1", (0.1, 0.5), (0.9, 0.5));
        AddRoute(11, "Ride", "b1", (0.1, 0.5), (0.9, 0.5));

        var index = Index(new HeatmapFilter(SportTypes: ["Ride"]));

        Assert.Equal(2, index.BusiestCount);
        Assert.Equal(["ride"], Tile(index, 0, 0, HeatmapGrouping.Sport).Groups.Select(g => g.Key));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(14)]
    [InlineData(16)]
    public void The_squares_of_all_tiles_together_are_all_the_squares(int z)
    {
        AddRoute(1, "Ride", null, (0.1, 0.1), (3.7, 2.9), (0.3, 2.8));
        var squares = Index().Squares(14);
        var found = new HashSet<(long, long)>();
        for (var x = (8000 << 2) >> (16 - z); x <= (8004 << 2) >> (16 - z); x++)
        {
            for (var y = (5000 << 2) >> (16 - z); y <= (5004 << 2) >> (16 - z); y++)
            {
                var runs = squares.RunsIn(z, x, y);
                for (var i = 0; i < runs.Count; i += 3)
                {
                    for (var n = 0; n < runs[i + 2]; n++) found.Add(((long)(x * Math.Pow(2, 14 - z)) + runs[i] + n, (long)(y * Math.Pow(2, 14 - z)) + runs[i + 1]));
                }
            }
        }

        Assert.Equal(squares.Count, found.Count);
        Assert.Contains((8000, 5000), found);
        Assert.Contains((8003, 5002), found);
    }

    [Fact]
    public void Ground_covered_is_where_the_count_is_not_zero()
    {
        AddRoute(1, "Ride", null, (0.1, 0.1), (0.3, 0.25));
        var index = Index();
        var grid = HeatGrid.Build(index.Set, index.Routes);
        double lat = index.Set.Lat(0), lng = index.Set.Lng(0);

        var cells = index.CellsIn(lat - 0.002, lng - 0.002, lat + 0.002, lng + 0.002).Chunk(2).Select(c => (c[0], c[1])).ToHashSet();

        for (var dLat = -0.0019; dLat < 0.0019; dLat += 0.0001)
        {
            for (var dLng = -0.0019; dLng < 0.0019; dLng += 0.0001)
            {
                var cell = (HeatGrid.CellOf((lng + dLng) * index.Projection.Kx), HeatGrid.CellOf((lat + dLat) * index.Projection.Ky));
                Assert.Equal(grid.CountAt(lat + dLat, lng + dLng) > 0, cells.Contains(cell));
            }
        }
    }
}
