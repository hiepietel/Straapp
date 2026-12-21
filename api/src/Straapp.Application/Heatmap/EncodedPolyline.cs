using System.Text;

namespace Straapp.Application.Heatmap;

/// <summary>Google's encoded polyline format, in whole 1e-5 degrees: exactly what Strava stores, so nothing is rounded.</summary>
public static class EncodedPolyline
{
    /// <summary>How many points a polyline holds, without decoding it.</summary>
    public static int CountPoints(string polyline)
    {
        // Every number ends with the one character whose continuation bit is off.
        var numbers = 0;
        foreach (var c in polyline)
        {
            if (c - 63 < 0x20) numbers++;
        }
        return numbers / 2;
    }

    /// <summary>Decodes into the start of both spans, which must hold <see cref="CountPoints"/> values.</summary>
    public static void Decode(string polyline, Span<int> latE5, Span<int> lngE5)
    {
        var index = 0;
        int lat = 0, lng = 0;
        for (var i = 0; i < latE5.Length; i++)
        {
            lat += Next(polyline, ref index);
            lng += Next(polyline, ref index);
            latE5[i] = lat;
            lngE5[i] = lng;
        }
    }

    /// <summary>Appends one point as its difference from the previous one.</summary>
    public static void Append(StringBuilder polyline, int deltaLatE5, int deltaLngE5)
    {
        AppendNumber(polyline, deltaLatE5);
        AppendNumber(polyline, deltaLngE5);
    }

    private static int Next(string polyline, ref int index)
    {
        int shift = 0, result = 0, b;
        do
        {
            b = polyline[index++] - 63;
            result |= (b & 0x1f) << shift;
            shift += 5;
        } while (b >= 0x20);
        return (result & 1) != 0 ? ~(result >> 1) : result >> 1;
    }

    private static void AppendNumber(StringBuilder polyline, int value)
    {
        var v = value < 0 ? ~(value << 1) : value << 1;
        while (v >= 0x20)
        {
            polyline.Append((char)((0x20 | (v & 0x1f)) + 63));
            v >>= 5;
        }
        polyline.Append((char)(v + 63));
    }
}
