import type { SyncState } from "../types/sync";

export const SYNC_STATE_LABELS: Record<SyncState, string> = {
  idle: "Idle",
  queued: "Queued",
  running: "Running",
  completed: "Completed",
  failed: "Failed",
};
