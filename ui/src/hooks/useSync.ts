import { useCallback, useEffect, useRef, useState } from "react";
import { fetchSyncStatus, startSync } from "../services/syncApi";
import type { SyncReport } from "../types/sync";
import { getErrorMessage } from "../utils/errors";

const POLL_MS = 3000;

export interface UseSyncResult {
  /** Null until the first answer; afterwards the last known one, even if a refresh fails. */
  report: SyncReport | null;
  /** A sync is queued or running, so another can't start. */
  busy: boolean;
  /** Waiting for the API to accept a sync. */
  starting: boolean;
  /** The last start was refused because a sync was already going. */
  alreadyRunning: boolean;
  error: string | null;
  refresh: () => void;
  start: () => void;
}

/** The sync's state, asked again every few seconds only while one is queued or running. */
export function useSync(): UseSyncResult {
  const [report, setReport] = useState<SyncReport | null>(null);
  const [starting, setStarting] = useState(false);
  const [alreadyRunning, setAlreadyRunning] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Only the newest request may change the state: an older, slower answer would bring back "idle"
  // after a start. Leaving the page counts as newer too.
  const latest = useRef(0);

  const load = useCallback(async () => {
    const request = ++latest.current;
    try {
      const next = await fetchSyncStatus();
      if (request !== latest.current) return;
      setReport(next);
      setError(null);
    } catch (err) {
      if (request === latest.current) setError(getErrorMessage(err));
    }
  }, []);

  useEffect(() => {
    void load();
    return () => {
      latest.current++;
    };
  }, [load]);

  const state = report?.progress.state;
  const busy = state === "queued" || state === "running";

  useEffect(() => {
    if (!busy) return;
    let active = true;
    let timer: number;
    // Counted from the previous answer, so slow answers don't pile up.
    const pollLater = () => {
      timer = window.setTimeout(async () => {
        await load();
        if (active) pollLater();
      }, POLL_MS);
    };
    pollLater();
    return () => {
      active = false;
      window.clearTimeout(timer);
    };
  }, [busy, load]);

  const refresh = useCallback(() => {
    setAlreadyRunning(false);
    void load();
  }, [load]);

  const start = useCallback(async () => {
    const request = ++latest.current;
    setStarting(true);
    setAlreadyRunning(false);
    setError(null);
    try {
      const progress = await startSync();
      if (request !== latest.current) return;
      if (progress) {
        setReport((previous) => previous && { ...previous, progress });
      } else {
        setAlreadyRunning(true);
        await load();
      }
    } catch (err) {
      if (request === latest.current) setError(getErrorMessage(err));
    } finally {
      setStarting(false);
    }
  }, [load]);

  return { report, busy, starting, alreadyRunning: alreadyRunning && busy, error, refresh, start };
}
