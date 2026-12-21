namespace Straapp.Application.Heatmap;

public static class RoutesNear
{
    /// <summary>Indexes of the shown routes passing within <paramref name="toleranceM"/> metres of a point, oldest first.</summary>
    public static IReadOnlyList<int> Find(HeatmapIndex index, double lat, double lng, double toleranceM)
    {
        var set = index.Set;
        var (kx, ky) = MetreProjection.At(lat);
        double dLat = toleranceM / ky, dLng = toleranceM / kx, px = lng * kx, py = lat * ky;

        // The same box on the web map (whose rows run south), to pass over whatever is far away.
        var (minX, minY) = WebMercator.ToWorld(lat + dLat, lng - dLng);
        var (maxX, maxY) = WebMercator.ToWorld(lat - dLat, lng + dLng);

        var hits = new List<int>();
        foreach (var c in set.Chunks)
        {
            if (!index.IsIncluded[c.Route] || (hits.Count > 0 && hits[^1] == c.Route)) continue;
            if (c.MinX > maxX || c.MaxX < minX || c.MinY > maxY || c.MaxY < minY) continue;
            for (var i = c.From; i < c.To; i++)
            {
                if (Distance(px, py, set.Lng(i) * kx, set.Lat(i) * ky, set.Lng(i + 1) * kx, set.Lat(i + 1) * ky) > toleranceM) continue;
                hits.Add(c.Route);
                break;
            }
        }
        return hits;
    }

    /// <summary>From a point to the segment a–b, all in metres.</summary>
    private static double Distance(double px, double py, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay;
        var squared = dx * dx + dy * dy;
        var t = squared == 0 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / squared, 0, 1);
        double ex = px - (ax + t * dx), ey = py - (ay + t * dy);
        return Math.Sqrt(ex * ex + ey * ey);
    }
}
