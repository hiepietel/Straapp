import { useCallback, useEffect, useRef, useState } from "react";
import { fetchSyncHistory } from "../services/syncApi";
import type { SyncRun } from "../types/sync";
import { getErrorMessage } from "../utils/errors";

export interface UseSyncHistoryResult {
  /** Newest first. Null until the first answer; afterwards kept even if a refresh fails. */
  runs: SyncRun[] | null;
  hasMore: boolean;
  loadingMore: boolean;
  error: string | null;
  refresh: () => void;
  loadMore: () => void;
  /** Asks again for the page that failed. */
  retry: () => void;
}

/** Past syncs, a page at a time; starts over from the newest when `busy` ends, i.e. a sync has finished. */
export function useSyncHistory(busy: boolean): UseSyncHistoryResult {
  const [runs, setRuns] = useState<SyncRun[] | null>(null);
  const [hasMore, setHasMore] = useState(false);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // The page last asked for: the one to retry, or to go on from.
  const page = useRef(1);
  // Only the newest request may change the state; leaving the page counts as newer too.
  const latest = useRef(0);

  const load = useCallback(async (nextPage: number) => {
    const request = ++latest.current;
    page.current = nextPage;
    setLoadingMore(nextPage > 1);
    setError(null);
    try {
      const next = await fetchSyncHistory(nextPage);
      if (request !== latest.current) return;
      setRuns((previous) => {
        if (nextPage === 1 || !previous) return next.runs;
        // A sync that started meanwhile pushes runs we already have onto this page.
        const known = new Set(previous.map((run) => run.id));
        return [...previous, ...next.runs.filter((run) => !known.has(run.id))];
      });
      setHasMore(next.hasMore);
    } catch (err) {
      if (request === latest.current) setError(getErrorMessage(err));
    } finally {
      if (request === latest.current) setLoadingMore(false);
    }
  }, []);

  useEffect(() => {
    void load(1);
    return () => {
      latest.current++;
    };
  }, [load]);

  const wasBusy = useRef(busy);
  useEffect(() => {
    if (wasBusy.current && !busy) void load(1);
    wasBusy.current = busy;
  }, [busy, load]);

  const refresh = useCallback(() => void load(1), [load]);
  const loadMore = useCallback(() => void load(page.current + 1), [load]);
  const retry = useCallback(() => void load(page.current), [load]);

  return { runs, hasMore, loadingMore, error, refresh, loadMore, retry };
}
