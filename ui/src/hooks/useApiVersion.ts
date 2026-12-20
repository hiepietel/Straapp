import { useEffect, useState } from "react";
import { fetchApiVersion } from "../services/versionApi";
import type { AppVersion } from "../types/version";

/**
 * The API's version, fetched once. Null while loading, in demo mode or when the API can't be
 * reached: the footer then shows only the UI's version, and nothing else on the page is affected.
 */
export function useApiVersion(): AppVersion | null {
  const [apiVersion, setApiVersion] = useState<AppVersion | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    fetchApiVersion(controller.signal)
      .then((version) => {
        if (!controller.signal.aborted) setApiVersion(version);
      })
      .catch(() => {
        // Unreachable or not deployed yet: deliberately quiet, see above.
      });
    return () => controller.abort();
  }, []);

  return apiVersion;
}
