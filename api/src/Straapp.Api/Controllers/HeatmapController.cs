using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Straapp.Application.Heatmap;

namespace Straapp.Api.Controllers;

/// <summary>
/// The heatmap page, from the stored activities only. Every endpoint takes the same filter: `from` and
/// `to` (local days, both included), `sportType` and `gearId` (repeat for several); leave all out for the
/// whole history. Counts always cover everything the filter picks, whatever part of the map is asked for.
/// </summary>
[ApiController]
[Authorize]
[Route("api/heatmap")]
public sealed class HeatmapController(HeatmapService heatmap) : ControllerBase
{
    /// <summary>The totals, what there is to filter by and where the routes are; the lines themselves come as tiles.</summary>
    [HttpGet]
    public async Task<ActionResult<HeatmapReport>> Get([FromQuery] HeatmapQuery query, CancellationToken ct) =>
        await heatmap.GetReportAsync(User.GetAthleteId(), query.Filter, ct);

    /// <summary>
    /// The lines in one tile of the usual web-map grid, detailed enough to be drawn 512 pixels wide. Every street
    /// is there about once, with how often it was travelled (or by sport or gear).
    /// </summary>
    [HttpGet("tiles/{z:int}/{x:int}/{y:int}")]
    public async Task<ActionResult<HeatmapTile>> GetTile(
        [Range(0, HeatmapTiles.MaxZoom)] int z, int x, int y, [FromQuery] HeatmapQuery query, CancellationToken ct,
        HeatmapGrouping by = HeatmapGrouping.Heat)
    {
        if (!TileExists(z, x, y)) return NoSuchTile();
        return await heatmap.GetTileAsync(User.GetAthleteId(), query.Filter, query.Version, z, x, y, by, ct);
    }

    /// <summary>How many squares of a map zoom were visited (14: squadrats, 17: squadratinhos), and the largest block of them.</summary>
    [HttpGet("squares/{zoom:int}")]
    public async Task<ActionResult<SquaresReport>> GetSquares(
        [Range(VisitedSquares.MinZoom, VisitedSquares.MaxZoom)] int zoom, [FromQuery] HeatmapQuery query, CancellationToken ct) =>
        await heatmap.GetSquaresAsync(User.GetAthleteId(), query.Filter, query.Version, zoom, ct);

    /// <summary>The visited squares in one tile of the map.</summary>
    [HttpGet("squares/{zoom:int}/tiles/{z:int}/{x:int}/{y:int}")]
    public async Task<ActionResult<SquaresTile>> GetSquaresTile(
        [Range(VisitedSquares.MinZoom, VisitedSquares.MaxZoom)] int zoom, [Range(0, HeatmapTiles.MaxZoom)] int z, int x, int y,
        [FromQuery] HeatmapQuery query, CancellationToken ct)
    {
        if (!TileExists(z, x, y)) return NoSuchTile();
        return await heatmap.GetSquaresTileAsync(User.GetAthleteId(), query.Filter, query.Version, zoom, z, x, y, ct);
    }

    /// <summary>Places where many activities start or finish, busiest first.</summary>
    /// <param name="radius">Metres: ends closer than this count as the same place.</param>
    /// <param name="minCount">Fewest activities that make a place worth listing.</param>
    [HttpGet("spots")]
    public async Task<ActionResult<IReadOnlyList<Spot>>> GetSpots(
        [FromQuery] HeatmapQuery query, CancellationToken ct, SpotKind kind = SpotKind.Both,
        [Range(10, 10_000)] double radius = 200, [Range(1, int.MaxValue)] int minCount = 5) =>
        Ok(await heatmap.GetSpotsAsync(User.GetAthleteId(), query.Filter, query.Version, kind, radius, minCount, ct));

    /// <summary>The ground covered within a box, to tell which roads have been travelled.</summary>
    [HttpGet("ground")]
    public async Task<ActionResult<CoveredGround>> GetGround(
        [Range(-90, 90)] double south, double west, [Range(-90, 90)] double north, double east,
        [FromQuery] HeatmapQuery query, CancellationToken ct) =>
        await heatmap.GetCoveredGroundAsync(User.GetAthleteId(), query.Filter, query.Version, south, west, north, east, ct);

    /// <summary>The activities that went through a place: how many, and the newest by name.</summary>
    /// <param name="tolerance">How far away they may have passed, metres.</param>
    [HttpGet("activities")]
    public async Task<ActionResult<ActivitiesHere>> GetActivities(
        [Range(-89, 89)] double lat, double lng, [Range(0, 1_000_000)] double tolerance, [FromQuery] HeatmapQuery query, CancellationToken ct) =>
        await heatmap.GetActivitiesNearAsync(User.GetAthleteId(), query.Filter, query.Version, lat, lng, tolerance, ct);

    private static bool TileExists(int z, int x, int y) => x >= 0 && y >= 0 && x < 1 << z && y < 1 << z;

    private ObjectResult NoSuchTile() => Problem("There is no such tile.", statusCode: StatusCodes.Status400BadRequest);
}

/// <summary>The filter every heatmap endpoint takes.</summary>
public sealed class HeatmapQuery : IValidatableObject
{
    /// <summary>First local day to include.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Last local day to include.</summary>
    public DateOnly? To { get; set; }

    /// <summary>Strava sport types to include, e.g. "GravelRide"; none for all.</summary>
    public string[] SportType { get; set; } = [];

    /// <summary>Gear to include; none for all.</summary>
    public string[] GearId { get; set; } = [];

    /// <summary>The report's version, so the rest matches it and the database needn't be asked again.</summary>
    public string? Version { get; set; }

    internal HeatmapFilter Filter => new(From, To, SportType, GearId);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From > To) yield return new ValidationResult("from must not be after to.", [nameof(From)]);
    }
}
