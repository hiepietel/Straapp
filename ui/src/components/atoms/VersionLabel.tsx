import type { AppVersion } from "../../types/version";
import { formatVersion } from "../../utils/version";

export interface VersionLabelProps {
  /** "UI" or "API". */
  label: string;
  version: AppVersion;
}

/** "UI 0.2.0+abc1234", with the build time in the tooltip when the build knows it. */
export default function VersionLabel({ label, version }: VersionLabelProps) {
  const builtAt = version.builtAt ? new Date(version.builtAt) : null;
  const title =
    builtAt && !Number.isNaN(builtAt.getTime()) ? `${label} built ${builtAt.toLocaleString()}` : `${label}: local build`;

  return (
    <span title={title} className="whitespace-nowrap">
      {label} <span className="num font-semibold">{formatVersion(version)}</span>
    </span>
  );
}
