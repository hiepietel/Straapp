import { ChevronDown } from "lucide-react";
import StatItem from "./StatItem";
import SyncErrorList from "./SyncErrorList";
import { formatDateTime, formatDuration } from "../../utils/format";
import { SYNC_STATE_LABELS } from "../../utils/sync";
import type { SyncRun, SyncSource } from "../../types/sync";

const SOURCE_LABELS: Record<SyncSource, string> = {
  scheduled: "Automatic",
  manual: "Manual",
};

const plural = (count: number, noun: string): string => `${count.toLocaleString()} ${noun}${count === 1 ? "" : "s"}`;

function durationOf({ state, startedAt, finishedAt }: SyncRun): string {
  if (finishedAt) return formatDuration(Math.round((Date.parse(finishedAt) - Date.parse(startedAt)) / 1000));
  return state === "running" ? "Not finished yet" : "Unknown duration";
}

export interface SyncRunItemProps {
  run: SyncRun;
}

/** One past sync: its headline figures, and the rest once opened. */
export default function SyncRunItem({ run }: SyncRunItemProps) {
  const { state, source, year, total, skipped, synced, errorCount, message, errors, startedAt, finishedAt } = run;
  // The counts are only recorded when a sync ends, so one that was cut off has none.
  const counted = finishedAt !== null;

  return (
    <details className="group">
      <summary className="flex cursor-pointer list-none items-center gap-3 px-4 py-3 [&::-webkit-details-marker]:hidden">
        <span className="min-w-0 flex-1">
          <span className="flex flex-wrap items-baseline justify-between gap-x-3">
            <span className="num font-semibold">{formatDateTime(startedAt)}</span>
            <span className={`text-sm font-semibold ${state === "failed" ? "text-alert" : ""}`}>
              {SYNC_STATE_LABELS[state]}
            </span>
          </span>
          <span className="num mt-0.5 flex flex-wrap gap-x-3 text-sm text-mute">
            <span>{SOURCE_LABELS[source]}</span>
            <span>{durationOf(run)}</span>
            {counted && <span>{synced.toLocaleString()} new</span>}
            {counted && <span className={errorCount > 0 ? "text-alert" : ""}>{plural(errorCount, "error")}</span>}
          </span>
        </span>
        <ChevronDown
          className="size-5 shrink-0 text-mute transition-transform group-open:rotate-180 motion-reduce:transition-none"
          aria-hidden="true"
        />
      </summary>

      <div className="px-4 pb-4">
        {message && <p className={`text-sm break-words ${state === "failed" ? "text-alert" : ""}`}>{message}</p>}
        <dl className="mt-3 grid grid-cols-2 gap-x-4 gap-y-3 sm:grid-cols-4">
          <StatItem label="Scope" value={year ?? "Whole history"} />
          {counted && (
            <>
              <StatItem label="On Strava" value={total.toLocaleString()} />
              <StatItem label="Already stored" value={skipped.toLocaleString()} />
              <StatItem label="New" value={synced.toLocaleString()} />
            </>
          )}
        </dl>
        {errorCount > 0 && <SyncErrorList errors={errors} count={errorCount} />}
      </div>
    </details>
  );
}
