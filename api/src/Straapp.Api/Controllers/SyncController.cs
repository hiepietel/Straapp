using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Straapp.Api.Sync;
using Straapp.Application.Strava;
using Straapp.Application.Sync;
using Straapp.Domain.Sync;

namespace Straapp.Api.Controllers;

/// <summary>Copies Strava activities into the database. Log in at /api/auth/login first.</summary>
[ApiController]
[Authorize]
[Route("api/sync")]
public sealed class SyncController(
    SyncQueue queue,
    SyncStatus status,
    SyncSchedule schedule,
    SyncHistory history,
    IStravaAuthService auth,
    IStravaRateLimitStatus rateLimit,
    TimeProvider time)
    : ControllerBase
{
    /// <summary>
    /// Starts syncing the whole history in the background, newest first (the scheduled job does the same
    /// every few hours). Activities already stored are skipped unless <paramref name="force"/> is set.
    /// Follow progress at GET /api/sync/status.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<SyncProgress>(StatusCodes.Status202Accepted)]
    public IActionResult StartAll(bool force = false) => Start(new SyncRequest(Year: null, force, SyncSource.Manual));

    /// <summary>Like POST /api/sync, for the activities of one <paramref name="year"/> only.</summary>
    [HttpPost("{year:int}")]
    [ProducesResponseType<SyncProgress>(StatusCodes.Status202Accepted)]
    public IActionResult StartYear(int year, bool force = false)
    {
        if (year < 2009 || year > time.GetUtcNow().Year)
        {
            return Problem($"Pick a year between 2009 (Strava's start) and {time.GetUtcNow().Year}.",
                statusCode: StatusCodes.Status400BadRequest);
        }
        return Start(new SyncRequest(year, force, SyncSource.Manual));
    }

    private IActionResult Start(SyncRequest request)
    {
        if (!auth.IsSignedIn)
        {
            return Problem("You are not logged in to Strava. Open /api/auth/login first.",
                statusCode: StatusCodes.Status401Unauthorized);
        }
        if (!queue.TryStart(request))
        {
            return Problem("A sync is already running. Check GET /api/sync/status.", statusCode: StatusCodes.Status409Conflict);
        }

        return AcceptedAtAction(nameof(GetStatus), status.Current);
    }

    /// <summary>
    /// The current (or last) sync since the API started, the Strava quota, and when the next scheduled
    /// sync is planned (<c>nextRunAt</c>; null when the schedule is off,
    /// or while nobody is logged in to Strava).
    /// </summary>
    [HttpGet("status")]
    public IActionResult GetStatus() => Ok(new
    {
        progress = status.Current,
        nextRunAt = schedule.NextRunAt,
        rateLimit = new { pausedUntil = rateLimit.PausedUntil, usage = rateLimit.LastUsage },
    });

    /// <summary>
    /// Past syncs (and the running one), newest first, from the database only; they survive an API restart.
    /// The newest 200 are kept.
    /// </summary>
    /// <param name="page">From 1.</param>
    /// <param name="pageSize">Up to 100.</param>
    [HttpGet("history")]
    public async Task<ActionResult<SyncHistoryPage>> GetHistory(CancellationToken ct, int page = 1, int pageSize = 20)
    {
        if (page < 1) return Problem("page starts at 1.", statusCode: StatusCodes.Status400BadRequest);
        if (pageSize is < 1 or > SyncHistory.MaxPageSize)
        {
            return Problem($"Pick a pageSize between 1 and {SyncHistory.MaxPageSize}.", statusCode: StatusCodes.Status400BadRequest);
        }
        return await history.GetPageAsync(page, pageSize, ct);
    }
}
