/** Which build is running: `GET /api/version` for the API, or the UI's own build constants. */
export interface AppVersion {
  /** SemVer, e.g. "0.2.0". */
  version: string;
  /** Short (7 character) commit hash, or null when the build didn't know it. */
  commit: string | null;
  /** ISO 8601 build time, or null for a local build. */
  builtAt: string | null;
}
