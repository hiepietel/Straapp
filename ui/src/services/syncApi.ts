import { ApiError, apiGet, apiPost } from "./api";
import { isDemo } from "./auth";
import type { SyncProgress, SyncReport } from "../types/sync";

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

function demoReport(): SyncReport {
  const hoursFromNow = (hours: number) => new Date(Date.now() + hours * 3_600_000).toISOString();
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
