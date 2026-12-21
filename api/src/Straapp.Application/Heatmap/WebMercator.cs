namespace Straapp.Application.Heatmap;

/// <summary>The projection and tile numbering every web map uses.</summary>
public static class WebMercator
{
    private const double WorldSize = 4_294_967_296; // 2^32

    /// <summary>Where a point is on the zoom's tile grid, in (fractional) tiles.</summary>
    public static (double X, double Y) ToTile(double lat, double lng, int zoom)
    {
        var n = (double)(1L << zoom);
        var rad = lat * Math.PI / 180;
        return ((lng + 180) / 360 * n, (1 - Math.Log(Math.Tan(rad) + 1 / Math.Cos(rad)) / Math.PI) / 2 * n);
    }

    /// <summary>The point on a map whose sides are 2^32 long: under a centimetre per unit.</summary>
    public static (uint X, uint Y) ToWorld(double lat, double lng)
    {
        var (x, y) = ToTile(lat, lng, 0);
        return (ToUnit(x), ToUnit(y));
    }

    private static uint ToUnit(double fraction) => (uint)Math.Clamp(fraction * WorldSize, 0, uint.MaxValue);
}
