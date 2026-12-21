import { useCallback, useEffect, useState } from "react";
import { fetchHeatmap } from "../services/heatmapApi";
import type { HeatmapFilter, HeatmapSource } from "../types/heatmap";
import { getErrorMessage } from "../utils/errors";

export type HeatmapStatus = "loading" | "ready" | "error";

/** The heatmap's report for a filter (keep the object stable). The previous one stays until the new one arrives. */
export function useHeatmap(filter: HeatmapFilter): {
  source: HeatmapSource | null;
  status: HeatmapStatus;
  error: string | null;
  retry: () => void;
} {
  const [source, setSource] = useState<HeatmapSource | null>(null);
  const [status, setStatus] = useState<HeatmapStatus>("loading");
  const [error, setError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    setStatus("loading");
    setError(null);

    fetchHeatmap(filter, controller.signal)
      .then((report) => {
        if (controller.signal.aborted) return;
        setSource({ filter, report });
        setStatus("ready");
      })
      .catch((err: unknown) => {
        if (controller.signal.aborted) return;
        setError(getErrorMessage(err));
        setStatus("error");
      });

    return () => controller.abort();
  }, [filter, attempt]);

  const retry = useCallback(() => setAttempt((n) => n + 1), []);

  return { source, status, error, retry };
}
