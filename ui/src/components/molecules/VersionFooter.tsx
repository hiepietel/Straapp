import { TriangleAlert } from "lucide-react";
import VersionLabel from "../atoms/VersionLabel";
import type { AppVersion } from "../../types/version";
import { isSameVersion } from "../../utils/version";

export interface VersionFooterProps {
  ui: AppVersion;
  /** Null when the API's version isn't known (loading, demo mode, API unreachable): only the UI's is shown. */
  api: AppVersion | null;
}

// Which builds are running. A mismatch usually means an old copy of the app cached in the
// browser (or a pod not yet restarted after a deploy), so it says how to fix that.
export default function VersionFooter({ ui, api }: VersionFooterProps) {
  const mismatch = api !== null && !isSameVersion(ui, api);

  return (
    <footer className="mx-auto mt-6 flex max-w-6xl flex-col items-center gap-2 px-4 pb-[calc(1.5rem+var(--bottom-nav))] text-xs text-mute sm:px-6">
      <p className="flex flex-wrap items-center justify-center gap-x-2">
        <VersionLabel label="UI" version={ui} />
        {api && (
          <>
            <span aria-hidden="true">·</span>
            <VersionLabel label="API" version={api} />
          </>
        )}
      </p>
      {mismatch && (
        <p
          role="status"
          className="flex items-center gap-2 rounded-md border border-alert/40 bg-alert/10 px-3 py-1.5 font-semibold text-alert"
        >
          <TriangleAlert className="size-4 shrink-0" aria-hidden="true" />
          <span>
            The app and the API are different versions. Refresh the page (Ctrl+Shift+R) to load the latest app.
          </span>
        </p>
      )}
    </footer>
  );
}
