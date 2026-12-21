import { ApiError, apiGet, apiPost } from "./api";
import { isDemo } from "./auth";
import type { SyncHistoryPage, SyncProgress, SyncReport, SyncRun } from "../types/sync";

/** The API's own bookkeeping; never reaches Strava. */
export function fetchSyncStatus(): Promise<SyncReport> {
  if (isDemo) return Promise.resolve(demoReport());
  return apiGet<SyncReport>("/api/sync/status");
}

/**
 * Asks the API to sync the whole history in the background; stored activities are skipped.
 * Null when a sync was already queued or running.
 */
export async function startSync(): Promise<SyncProgress | null> {
  if (isDemo) return demoReport().progress;
  try {
    return await apiPost<SyncProgress>("/api/sync");
  } catch (err) {
    if (err instanceof ApiError && err.status === 409) return null;
    throw err;
  }
}

const HISTORY_PAGE_SIZE = 10;

/** Past syncs from the API's database, newest first. */
export async function fetchSyncHistory(page: number): Promise<SyncHistoryPage> {
  if (isDemo) {
    const end = page * HISTORY_PAGE_SIZE;
    const runs = demoRuns();
    return { runs: runs.slice(end - HISTORY_PAGE_SIZE, end), hasMore: runs.length > end };
  }
  return apiGet<SyncHistoryPage>("/api/sync/history", { page, pageSize: HISTORY_PAGE_SIZE });
}

const hoursFromNow = (hours: number) => new Date(Date.now() + hours * 3_600_000).toISOString();

/** A sync every six hours, a few of which went differently. */
function demoRuns(): SyncRun[] {
  const { progress } = demoReport();
  const special: Record<number, Partial<SyncRun>> = {
    0: { synced: progress.synced, skipped: progress.skipped, errorCount: 1, errors: progress.errors, message: progress.message },
    2: { source: "manual", year: 2025, total: 96, skipped: 96 },
    4: {
      state: "failed",
      skipped: 230,
      synced: 1,
      message: "Strava's rate limit is still exceeded after waiting for a new window. Run it again later; stored activities are skipped.",
    },
    7: {
      state: "failed",
      finishedAt: null,
      total: 0,
      skipped: 0,
      message:
        "Interrupted: the API stopped before the sync could finish. Stored activities are kept; run it again to continue.",
    },
  };
  return Array.from({ length: 14 }, (_, i) => {
    const total = 248 - i;
    return {
      id: 14 - i,
      state: "completed",
      source: "scheduled",
      year: null,
      startedAt: hoursFromNow(-2 - 6 * i),
      finishedAt: hoursFromNow(-1.95 - 6 * i),
      total,
      skipped: total,
      synced: 0,
      errorCount: 0,
      message: "Done.",
      errors: [],
      ...special[i],
    };
  });
}

function demoReport(): SyncReport {
  return {
    progress: {
      state: "completed",
      year: null,
      total: 248,
      skipped: 244,
      synced: 3,
      remaining: 0,
      errors: ["1001: Strava responded with 500."],
      current: null,
      message: "Done, but 1 activities failed; run again to retry them.",
      startedAt: hoursFromNow(-2),
      finishedAt: hoursFromNow(-1.95),
    },
    nextRunAt: hoursFromNow(4),
    rateLimit: { pausedUntil: null, usage: "read 42/100 (15 min), 310/1000 (day)" },
  };
}
