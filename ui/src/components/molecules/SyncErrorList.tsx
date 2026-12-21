export interface SyncErrorListProps {
  errors: readonly string[];
  /** All errors there were, when `errors` holds only the first ones. */
  count?: number;
}

/** One line per activity a sync could not fetch. */
export default function SyncErrorList({ errors, count = errors.length }: SyncErrorListProps) {
  return (
    <div className="mt-4 border-t border-line pt-4 text-sm">
      <h3 className="font-semibold text-alert">Errors ({count.toLocaleString()})</h3>
      {count > errors.length && <p className="mt-1 text-mute">Only the first {errors.length} were kept.</p>}
      <ul className="mt-2 max-h-64 list-disc space-y-1 overflow-y-auto pl-5 break-words">
        {errors.map((error, i) => (
          <li key={i}>{error}</li>
        ))}
      </ul>
    </div>
  );
}
