using Straapp.Application.GearStats;
using Straapp.Domain.Activities;

namespace Straapp.Application.Heatmap;

/// <summary>Everything about the shown activities except their lines, which come as tiles.</summary>
/// <param name="Version">Send it along when asking for the rest, so it matches this report.</param>
/// <param name="Activities">How many are shown.</param>
/// <param name="Distance">Metres, all shown activities together.</param>
/// <param name="BusiestCount">Activities through the busiest place: the hot end of the colour scale.</param>
/// <param name="Bounds">The box most of the shown routes are in; null with none.</param>
/// <param name="SportTypes">Strava's sport types in the date range, whatever the filters.</param>
/// <param name="Gear">The gear used in the date range, whatever the filters; most used first.</param>
/// <param name="Sports">The sport groups shown.</param>
/// <param name="GearIds">The gear shown; "" stands for activities without any.</param>
public sealed record HeatmapReport(
    string Version, int Activities, double Distance, int BusiestCount, HeatmapBounds? Bounds,
    IReadOnlyList<string> SportTypes, IReadOnlyList<GearLabel> Gear, IReadOnlyList<SportGroup> Sports, IReadOnlyList<string> GearIds);

public sealed record HeatmapBounds(double South, double West, double North, double East)
{
    /// <summary>
    /// The 2nd to 98th percentile of the points, so one holiday abroad doesn't zoom the map out to a
    /// whole continent. Null with no routes.
    /// </summary>
    public static HeatmapBounds? Of(HeatmapIndex index)
    {
        if (index.Routes.Count == 0) return null;
        var lats = new List<double>();
        var lngs = new List<double>();
        foreach (var r in index.Routes)
        {
            var route = index.Set.Routes[r];
            // A handful of points per route is plenty for a percentile.
            for (var i = 0; i < route.Count; i += Math.Max(1, route.Count / 20))
            {
                lats.Add(index.Set.Lat(route.First + i));
                lngs.Add(index.Set.Lng(route.First + i));
            }
        }
        lats.Sort();
        lngs.Sort();
        var trim = index.Routes.Count >= 20 ? 0.02 : 0;
        return new HeatmapBounds(At(lats, trim), At(lngs, trim), At(lats, 1 - trim), At(lngs, 1 - trim));

        static double At(List<double> values, double p) => values[(int)Math.Floor(p * (values.Count - 1) + 0.5)];
    }
}

/// <param name="Count">All activities that went through there.</param>
/// <param name="Newest">The latest of them, newest first.</param>
public sealed record ActivitiesHere(int Count, IReadOnlyList<ActivityHere> Newest);

/// <param name="Date">The local calendar day it started on.</param>
/// <param name="Distance">Metres.</param>
public sealed record ActivityHere(long Id, string Name, DateOnly Date, double Distance);

/// <summary>The visited squares of one map zoom.</summary>
public sealed record SquaresReport(int Count, SquareBlock? Largest);

/// <param name="Runs">Visited squares as runs along a row: column and row from the tile's corner, then length, one after another.</param>
public sealed record SquaresTile(IReadOnlyList<int> Runs);

/// <summary>The ground covered in a box, on a flat grid in metres.</summary>
/// <param name="Kx">Metres per degree of longitude.</param>
/// <param name="Ky">Metres per degree of latitude.</param>
/// <param name="CellM">Edge of a cell, metres.</param>
/// <param name="Cells">Column and row of every cell, one after another.</param>
public sealed record CoveredGround(double Kx, double Ky, double CellM, IReadOnlyList<int> Cells);
