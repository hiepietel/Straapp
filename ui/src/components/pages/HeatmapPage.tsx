import { useMemo, useState } from "react";
import DashboardTemplate from "../templates/DashboardTemplate";
import HeatmapMap from "../organisms/HeatmapMap";
import PeriodFilter, { defaultPeriod, periodDays } from "../molecules/PeriodFilter";
import PillMultiSelect from "../molecules/PillMultiSelect";
import SportTypeFilter from "../molecules/SportTypeFilter";
import Notice from "../molecules/Notice";
import Spinner from "../atoms/Spinner";
import { useHeatmap } from "../../hooks/useHeatmap";
import { isDemo } from "../../services/auth";
import { formatDistance } from "../../utils/format";
import type { HeatmapFilter } from "../../types/heatmap";

export default function HeatmapPage() {
  const [period, setPeriod] = useState(() => defaultPeriod("12m"));
  const [sportTypes, setSportTypes] = useState<ReadonlySet<string>>(new Set());
  const [gearIds, setGearIds] = useState<ReadonlySet<string>>(new Set());

  const { from, to } = periodDays(period);
  // The API ignores a choice that isn't in this date range (e.g. a bike you didn't ride then).
  const filter = useMemo<HeatmapFilter>(
    () => ({ from, to, sportTypes: [...sportTypes], gearIds: [...gearIds] }),
    [from, to, sportTypes, gearIds]
  );
  const { source, status, error, retry } = useHeatmap(filter);
  const report = source?.report;

  const presentTypes = report?.sportTypes ?? [];
  const gearOptions = useMemo(
    () => (report?.gear ?? []).map((g) => ({ id: g.id, label: g.retired ? `${g.name} (retired)` : g.name })),
    [report]
  );

  return (
    <DashboardTemplate
      header={
        <header className="pt-8">
          <h1 className="text-3xl font-extrabold tracking-tight">Heatmap</h1>
          <p className="mt-1 text-mute">Everywhere you've been. The more often, the hotter the colour.</p>
        </header>
      }
      notice={
        error ? (
          <Notice tone="error" actionLabel="Try again" onAction={retry}>
            {error}
          </Notice>
        ) : (
          isDemo && <Notice>You are seeing demo routes.</Notice>
        )
      }
      filters={
        <div className="flex flex-col gap-3">
          <PeriodFilter value={period} onChange={setPeriod} />
          {presentTypes.length > 1 && (
            <SportTypeFilter types={presentTypes} value={sportTypes} onChange={setSportTypes} />
          )}
          {gearOptions.length > 0 && (
            <PillMultiSelect options={gearOptions} value={gearIds} onChange={setGearIds} label="Filter by gear" />
          )}
          <p className="num flex items-center gap-3 text-sm text-mute" aria-live="polite">
            {report && (
              <span>
                {report.activities.toLocaleString()} {report.activities === 1 ? "activity" : "activities"} ·{" "}
                {formatDistance(report.distance)}
              </span>
            )}
            {status === "loading" && <Spinner label={report ? "Updating" : "Loading your routes"} />}
          </p>
        </div>
      }
    >
      {report?.activities === 0 && status === "ready" && (
        <div className="mb-4">
          <Notice>No activities with a route in this date range.</Notice>
        </div>
      )}
      <HeatmapMap source={source} />
    </DashboardTemplate>
  );
}
