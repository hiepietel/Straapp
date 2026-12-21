using Straapp.Application.Abstractions;
using Straapp.Application.GearStats;

namespace Straapp.Application.Heatmap;

/// <summary>
/// The heatmap page's data, from the stored activities only. Every figure is counted over all the
/// activities the filter picks; the map then loads just the tiles in view.
/// </summary>
public sealed class HeatmapService(IActivityRepository activities, IAthleteRepository athletes, HeatmapCache cache)
{
    /// <summary>How many of the activities at a place are listed by name.</summary>
    private const int MaxListed = 8;

    /// <summary>The totals and the filters' choices, always of the latest stored activities.</summary>
    public async Task<HeatmapReport> GetReportAsync(long athleteId, HeatmapFilter filter, CancellationToken ct = default)
    {
        var index = await IndexAsync(athleteId, filter, null, ct);
        var inRange = index.InRange.Select(r => index.Set.Routes[r]).ToList();
        var shown = index.Routes.Select(r => index.Set.Routes[r]).ToList();

        var gearIds = inRange.Where(r => r.GearId is not null).CountBy(r => r.GearId!).OrderByDescending(g => g.Value).Select(g => g.Key).ToList();
        return new HeatmapReport(
            index.Set.Version,
            shown.Count,
            shown.Sum(r => r.Distance),
            index.BusiestCount,
            HeatmapBounds.Of(index),
            inRange.Select(r => r.SportType).Distinct().ToList(),
            await GearNames.LabelAsync(athletes, athleteId, gearIds, ct),
            shown.Select(r => r.Sport).Distinct().Order().ToList(),
            shown.Select(r => r.GearId ?? "").Distinct().ToList());
    }

    /// <param name="version">From <see cref="HeatmapReport.Version"/>.</param>
    public async Task<HeatmapTile> GetTileAsync(
        long athleteId, HeatmapFilter filter, string? version, int z, int x, int y, HeatmapGrouping grouping, CancellationToken ct = default) =>
        HeatmapTiles.Render(await IndexAsync(athleteId, filter, version, ct), z, x, y, grouping, ct);

    public async Task<SquaresReport> GetSquaresAsync(
        long athleteId, HeatmapFilter filter, string? version, int zoom, CancellationToken ct = default)
    {
        var squares = (await IndexAsync(athleteId, filter, version, ct)).Squares(zoom);
        return new SquaresReport(squares.Count, squares.Largest);
    }

    public async Task<SquaresTile> GetSquaresTileAsync(
        long athleteId, HeatmapFilter filter, string? version, int zoom, int z, int x, int y, CancellationToken ct = default) =>
        new((await IndexAsync(athleteId, filter, version, ct)).Squares(zoom).RunsIn(z, x, y));

    public async Task<IReadOnlyList<Spot>> GetSpotsAsync(
        long athleteId, HeatmapFilter filter, string? version, SpotKind kind, double radiusM, int minCount, CancellationToken ct = default) =>
        FrequentSpots.Find(await IndexAsync(athleteId, filter, version, ct), kind, radiusM, minCount);

    /// <summary>The ground covered in a box, to tell which roads have been travelled.</summary>
    public async Task<CoveredGround> GetCoveredGroundAsync(
        long athleteId, HeatmapFilter filter, string? version, double south, double west, double north, double east, CancellationToken ct = default)
    {
        var index = await IndexAsync(athleteId, filter, version, ct);
        return new CoveredGround(index.Projection.Kx, index.Projection.Ky, HeatGrid.CellM, index.CellsIn(south, west, north, east));
    }

    /// <summary>The activities that passed within <paramref name="toleranceM"/> metres of a point.</summary>
    public async Task<ActivitiesHere> GetActivitiesNearAsync(
        long athleteId, HeatmapFilter filter, string? version, double lat, double lng, double toleranceM, CancellationToken ct = default)
    {
        var index = await IndexAsync(athleteId, filter, version, ct);
        var hits = RoutesNear.Find(index, lat, lng, toleranceM);
        return new ActivitiesHere(
            hits.Count,
            hits.AsEnumerable().Reverse().Take(MaxListed).Select(r => index.Set.Routes[r])
                .Select(r => new ActivityHere(r.Id, r.Name, r.Date, r.Distance)).ToList());
    }

    private Task<HeatmapIndex> IndexAsync(long athleteId, HeatmapFilter filter, string? version, CancellationToken ct) =>
        cache.GetAsync(
            athleteId, filter, version,
            async token =>
            {
                var stored = await activities.GetVersionAsync(athleteId, token);
                return $"{stored.Count}-{stored.LastSyncedAt?.UtcTicks ?? 0}";
            },
            async (current, token) => RouteSet.Create(current, await activities.GetRoutesAsync(athleteId, token), token),
            ct);
}
