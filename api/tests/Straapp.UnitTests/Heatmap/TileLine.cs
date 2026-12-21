using Straapp.Application.Heatmap;

namespace Straapp.UnitTests.Heatmap;

/// <summary>One straight piece of a tile's lines, decoded: its ends in 1e-5 degrees.</summary>
internal sealed record TileLine(string Key, int FromLat, int FromLng, int ToLat, int ToLng, int Zoom)
{
    public static IReadOnlyList<TileLine> Of(HeatmapTile tile, int zoom) =>
        tile.Groups.SelectMany(g => g.Lines.SelectMany(line =>
        {
            var count = EncodedPolyline.CountPoints(line);
            int[] lat = new int[count], lng = new int[count];
            EncodedPolyline.Decode(line, lat, lng);
            return Enumerable.Range(0, count - 1).Select(i => new TileLine(g.Key, lat[i], lng[i], lat[i + 1], lng[i + 1], zoom));
        })).ToList();

    /// <summary>From a point on the zoom's tile grid, in tiles.</summary>
    public double DistanceTo(double x, double y)
    {
        var (ax, ay) = WebMercator.ToTile(FromLat / 1e5, FromLng / 1e5, Zoom);
        var (bx, by) = WebMercator.ToTile(ToLat / 1e5, ToLng / 1e5, Zoom);
        double dx = bx - ax, dy = by - ay, squared = dx * dx + dy * dy;
        var t = squared == 0 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / squared, 0, 1);
        return Math.Sqrt(Math.Pow(x - ax - t * dx, 2) + Math.Pow(y - ay - t * dy, 2));
    }
}
