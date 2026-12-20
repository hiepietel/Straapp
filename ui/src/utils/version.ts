import type { AppVersion } from "../types/version";

/** "0.2.0+abc1234", or just "0.2.0" when the commit isn't known. */
export function formatVersion({ version, commit }: AppVersion): string {
  return commit ? `${version}+${commit}` : version;
}

/**
 * Whether the UI and the API come from the same release. The commits are compared only when both
 * builds know theirs (a local `npm run dev` has none), so a dev build against a deployed API with
 * the same version isn't flagged.
 */
export function isSameVersion(ui: AppVersion, api: AppVersion): boolean {
  if (ui.version.trim() !== api.version.trim()) return false;
  if (!ui.commit || !api.commit) return true;
  // Either side may carry a longer hash; the shorter one is a prefix of the longer.
  const [a, b] = [ui.commit.trim().toLowerCase(), api.commit.trim().toLowerCase()];
  return a.startsWith(b) || b.startsWith(a);
}
