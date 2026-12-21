import { useCallback, useEffect, useState } from "react";
import { getErrorMessage } from "../utils/errors";

/**
 * Whatever `load` returns, loaded again whenever it changes (so wrap it in useCallback); null while there
 * is nothing to load. The previous result stays until the new one arrives.
 */
export function useLoaded<T>(load: ((signal: AbortSignal) => Promise<T>) | null): {
  data: T | null;
  error: string | null;
  retry: () => void;
} {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    setError(null);
    if (!load) {
      setData(null);
      return;
    }
    const controller = new AbortController();
    load(controller.signal).then(
      (next) => {
        if (!controller.signal.aborted) setData(next);
      },
      (err: unknown) => {
        if (!controller.signal.aborted) setError(getErrorMessage(err));
      }
    );
    return () => controller.abort();
  }, [load, attempt]);

  const retry = useCallback(() => setAttempt((n) => n + 1), []);

  return { data, error, retry };
}
