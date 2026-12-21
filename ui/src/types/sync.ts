/** `GET /api/sync/status`: how copying activities from Strava into the database is going. */

export type SyncState = "idle" | "queued" | "running" | "completed" | "failed";

/** The current sync, or the last one since the API started: it is only kept in the API's memory. */
export interface SyncProgress {
  state: SyncState;
  /** Null when the sync covers the whole history. */
  year: number | null;
  /** Activities Strava has; 0 until they are listed. */
  total: number;
  /** Already in the database, so not fetched again. */
  skipped: number;
  synced: number;
  remaining: number;
  /** One line per activity that could not be fetched. */
  errors: string[];
  /** What is being fetched right now. */
  current: string | null;
  /** How the sync ended. */
  message: string | null;
  /** ISO date-times; both null while idle. */
  startedAt: string | null;
  finishedAt: string | null;
}

export interface SyncReport {
  progress: SyncProgress;
  /** When the next scheduled sync is planned; null when the schedule is off. */
  nextRunAt: string | null;
  rateLimit: {
    /** Set while requests wait for Strava's next 15-minute window. */
    pausedUntil: string | null;
    /** What Strava last reported, e.g. "read 42/100 (15 min), 310/1000 (day)". */
    usage: string | null;
  };
}
