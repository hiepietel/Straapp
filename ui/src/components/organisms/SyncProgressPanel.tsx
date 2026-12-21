import StatItem from "../molecules/StatItem";
import SyncErrorList from "../molecules/SyncErrorList";
import { formatDateTime } from "../../utils/format";
import { SYNC_STATE_LABELS } from "../../utils/sync";
import type { SyncProgress } from "../../types/sync";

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
        <p className="text-xl font-bold">{SYNC_STATE_LABELS[state]}</p>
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
        {SYNC_STATE_LABELS[state]}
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

      {errors.length > 0 && <SyncErrorList errors={errors} />}
    </section>
  );
}
