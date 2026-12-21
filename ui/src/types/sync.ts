/** `/api/sync`: how copying activities from Strava into the database is going. */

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
  /** When the next scheduled sync is planned; null when the schedule is off, or while nobody is logged in to Strava. */
  nextRunAt: string | null;
  rateLimit: {
    /** Set while requests wait for Strava's next 15-minute window. */
    pausedUntil: string | null;
    /** What Strava last reported, e.g. "read 42/100 (15 min), 310/1000 (day)". */
    usage: string | null;
  };
}

export type SyncSource = "scheduled" | "manual";

/** One sync from the history, which the API keeps in its database. */
export interface SyncRun {
  id: number;
  state: Extract<SyncState, "running" | "completed" | "failed">;
  source: SyncSource;
  /** Null when the sync covered the whole history. */
  year: number | null;
  startedAt: string;
  /** Null while running, and when the API was killed before it could record the end and the counts. */
  finishedAt: string | null;
  /** The counts are 0 until the sync ends. */
  total: number;
  skipped: number;
  synced: number;
  errorCount: number;
  message: string | null;
  /** The first errors only when there were very many; see `errorCount`. */
  errors: string[];
}

/** `GET /api/sync/history`: newest first. */
export interface SyncHistoryPage {
  runs: SyncRun[];
  hasMore: boolean;
}
