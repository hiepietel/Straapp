import DashboardTemplate from "../templates/DashboardTemplate";
import SyncProgressPanel from "../organisms/SyncProgressPanel";
import SyncHistoryPanel from "../organisms/SyncHistoryPanel";
import Notice from "../molecules/Notice";
import StatItem from "../molecules/StatItem";
import Button from "../atoms/Button";
import Spinner from "../atoms/Spinner";
import { useSync } from "../../hooks/useSync";
import { useSyncHistory } from "../../hooks/useSyncHistory";
import { formatDateTime } from "../../utils/format";

export default function SyncPage() {
  const { report, busy, starting, alreadyRunning, error, refresh, start } = useSync();
  const { refresh: refreshHistory, ...history } = useSyncHistory(busy);
  const pausedUntil = report?.rateLimit.pausedUntil;

  const refreshAll = () => {
    refresh();
    refreshHistory();
  };

  return (
    <DashboardTemplate
      header={
        <header className="flex flex-wrap items-end justify-between gap-4 pt-8">
          <div>
            <h1 className="text-3xl font-extrabold tracking-tight">Sync</h1>
            <p className="mt-1 text-mute">Copies new activities from Strava into your database.</p>
          </div>
          <div className="flex gap-2">
            <Button type="button" variant="ghost" onClick={refreshAll} disabled={starting}>
              Refresh
            </Button>
            <Button type="button" onClick={start} disabled={!report || busy || starting}>
              Sync now
            </Button>
          </div>
        </header>
      }
      notice={
        <div className="space-y-3 empty:hidden">
          {error && <Notice tone="error" actionLabel="Try again" onAction={refresh}>{error}</Notice>}
          {alreadyRunning && <Notice>A sync is already running. Its progress is shown below.</Notice>}
          {pausedUntil && (
            <Notice>Strava&apos;s rate limit is reached. The sync is paused until {formatDateTime(pausedUntil)}.</Notice>
          )}
        </div>
      }
    >
      {!report && !error && (
        <div className="flex justify-center py-24">
          <Spinner label="Loading sync status" />
        </div>
      )}

      {report && (
        <div className="space-y-6">
          <SyncProgressPanel progress={report.progress} />
          <section aria-label="Schedule" className="rounded-lg border border-line bg-chalk p-4">
            <dl className="grid grid-cols-1 gap-x-4 gap-y-3 sm:grid-cols-2">
              <StatItem
                label="Next automatic sync"
                value={report.nextRunAt ? formatDateTime(report.nextRunAt) : "Not scheduled"}
              />
              {report.rateLimit.usage && <StatItem label="Strava requests used" value={report.rateLimit.usage} />}
            </dl>
          </section>
        </div>
      )}

      <div className="mt-8">
        <SyncHistoryPanel {...history} />
      </div>
    </DashboardTemplate>
  );
}
