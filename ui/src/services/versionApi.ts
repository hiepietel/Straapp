import { isDemo } from "./auth";
import { readJson } from "./api";
import type { AppVersion } from "../types/version";

/** This UI's build, from the constants vite.config.ts defines. */
export const uiVersion: AppVersion = {
  version: __APP_VERSION__,
  commit: __APP_COMMIT__,
  builtAt: __APP_BUILD_TIME__,
};

/**
 * `GET /api/version`: which API build is running. Needs no login, so it is sent without the token
 * and a failure never ends the session. Null in demo mode, which has no API.
 */
export async function fetchApiVersion(signal?: AbortSignal): Promise<AppVersion | null> {
  if (isDemo) return null;
  const res = await fetch("/api/version", { headers: { Accept: "application/json" }, ...(signal && { signal }) });
  if (!res.ok) throw new Error(`The Straapp API responded with ${res.status}.`);
  return readJson<AppVersion>(res);
}
