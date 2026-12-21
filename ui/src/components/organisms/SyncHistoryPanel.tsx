import Notice from "../molecules/Notice";
import SyncRunItem from "../molecules/SyncRunItem";
import Button from "../atoms/Button";
import Spinner from "../atoms/Spinner";
import type { UseSyncHistoryResult } from "../../hooks/useSyncHistory";

export type SyncHistoryPanelProps = Omit<UseSyncHistoryResult, "refresh">;

/** Past syncs, newest first, a page at a time. */
export default function SyncHistoryPanel({ runs, hasMore, loadingMore, error, loadMore, retry }: SyncHistoryPanelProps) {
  return (
    <section aria-labelledby="sync-history-title" className="space-y-3">
      <h2 id="sync-history-title" className="text-lg font-bold">
        History
      </h2>

      {error && (
        <Notice tone="error" actionLabel="Try again" onAction={retry}>
          Could not load the history. {error}
        </Notice>
      )}

      {!runs && !error && (
        <div className="flex justify-center py-8">
          <Spinner label="Loading sync history" />
        </div>
      )}

      {runs?.length === 0 && (
        <p className="rounded-lg border border-line bg-chalk p-4 text-mute">
          No syncs yet. Each one is listed here once it starts.
        </p>
      )}

      {runs && runs.length > 0 && (
        <ul className="divide-y divide-line rounded-lg border border-line bg-chalk">
          {runs.map((run) => (
            <li key={run.id}>
              <SyncRunItem run={run} />
            </li>
          ))}
        </ul>
      )}

      {hasMore && !error && (
        <div className="flex justify-center">
          {loadingMore ? (
            <Spinner label="Loading more syncs" />
          ) : (
            <Button type="button" variant="ghost" onClick={loadMore}>
              Load more
            </Button>
          )}
        </div>
      )}
    </section>
  );
}
