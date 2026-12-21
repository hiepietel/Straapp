import StatItem from "../molecules/StatItem";
import { formatDateTime } from "../../utils/format";
import type { SyncProgress, SyncState } from "../../types/sync";

const STATE_LABELS: Record<SyncState, string> = {
  idle: "Idle",
  queued: "Queued",
  running: "Running",
  completed: "Completed",
  failed: "Failed",
};

export interface SyncProgressPanelProps {
  progress: SyncProgress;
}

/** The current or last sync: how far it is, and what went wrong. */
export default function SyncProgressPanel({ progress }: SyncProgressPanelProps) {
  const { state, year, total, skipped, synced, remaining, errors, current, message, startedAt, finishedAt } = progress;
  const busy = state === "queued" || state === "running";

  if (!startedAt) {
    return (
      <section aria-label="Sync status" className="rounded-lg border border-line bg-chalk p-4">
        <p className="text-xl font-bold">{STATE_LABELS[state]}</p>
        <p className="mt-1 text-mute">No sync since the API started</p>
      </section>
    );
  }

  return (
    <section aria-labelledby="sync-title" className="rounded-lg border border-line bg-chalk p-4">
      <h2 id="sync-title" className="text-sm font-semibold text-mute">
        {busy ? "Current sync" : "Last sync"} · {year ?? "whole history"}
      </h2>
      <p role="status" className={`mt-1 text-xl font-bold ${state === "failed" ? "text-alert" : ""}`}>
        {STATE_LABELS[state]}
      </p>
      {message && <p className={`mt-1 text-sm break-words ${state === "failed" ? "text-alert" : ""}`}>{message}</p>}

      <dl className="mt-4 grid grid-cols-1 gap-x-4 gap-y-3 sm:grid-cols-2">
        <StatItem label="Started" value={formatDateTime(startedAt)} />
        <StatItem label="Finished" value={finishedAt ? formatDateTime(finishedAt) : "Not yet"} />
      </dl>

      {total > 0 && (
        <progress
          aria-label="Activities processed"
          value={total - remaining}
          max={total}
          className="mt-4 block h-2 w-full accent-ink"
        />
      )}
      <dl className="mt-4 grid grid-cols-2 gap-x-4 gap-y-3 sm:grid-cols-4">
        <StatItem label="On Strava" value={total.toLocaleString()} />
        <StatItem label="Already stored" value={skipped.toLocaleString()} />
        <StatItem label="Synced" value={synced.toLocaleString()} />
        <StatItem label="Remaining" value={remaining.toLocaleString()} />
      </dl>

      {current && (
        <p className="mt-4 text-sm break-words text-mute">
          Fetching now: <span className="font-semibold text-ink">{current}</span>
        </p>
      )}

      {errors.length > 0 && (
        <div className="mt-4 border-t border-line pt-4 text-sm">
          <h3 className="font-semibold text-alert">Errors ({errors.length})</h3>
          <ul className="mt-2 max-h-64 list-disc space-y-1 overflow-y-auto pl-5 break-words">
            {errors.map((error, i) => (
              <li key={i}>{error}</li>
            ))}
          </ul>
        </div>
      )}
    </section>
  );
}
