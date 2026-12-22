import type { ReactNode } from "react";

export interface RowCard {
  id: string | number;
  title: ReactNode;
  /** The row's main figure, opposite the title. */
  value: ReactNode;
  /** A bar under them, 0–1. */
  share?: { fraction: number; color: string };
  details: readonly { label: string; value: ReactNode }[];
}

export interface RowCardsProps {
  /** Names the list for screen readers, like a table's caption. */
  label: string;
  rows: readonly RowCard[];
}

// A wide table's rows for a phone: nothing is off to the side. Goes next to the table itself, which
// is hidden there (`max-sm:hidden`).
export default function RowCards({ label, rows }: RowCardsProps) {
  return (
    <ul aria-label={label} className="divide-y divide-line rounded-lg border border-line bg-chalk text-sm sm:hidden">
      {rows.map(({ id, title, value, share, details }) => (
        <li key={id} className="px-3 py-2.5">
          <div className="flex items-baseline justify-between gap-3">
            <span className="min-w-0 font-semibold break-words">{title}</span>
            <span className="num shrink-0 text-base font-bold">{value}</span>
          </div>
          {share && (
            <div aria-hidden="true" className="my-1.5 h-2 rounded-full bg-line">
              <div className="h-full rounded-full" style={{ width: `${share.fraction * 100}%`, backgroundColor: share.color }} />
            </div>
          )}
          <dl className="mt-0.5 flex flex-wrap gap-x-4 gap-y-0.5">
            {details.map((d) => (
              <div key={d.label} className="flex items-baseline gap-1.5">
                <dt className="text-mute">{d.label}</dt>
                <dd className="num">{d.value}</dd>
              </div>
            ))}
          </dl>
        </li>
      ))}
    </ul>
  );
}
