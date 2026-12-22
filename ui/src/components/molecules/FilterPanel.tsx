import { useId, useRef, useState } from "react";
import type { ReactNode } from "react";
import { ChevronDown, SlidersHorizontal } from "lucide-react";
import Button from "../atoms/Button";

export interface FilterPanelProps {
  /** What is chosen now, e.g. "Last 12 months · Rides". */
  summary: string;
  /** What the filters are for, or what they add up to. */
  caption?: string;
  children: ReactNode;
}

// On a phone the filters fold into one button that says what is chosen, so the page's content is on
// the first screen. On anything wider they are simply there.
export default function FilterPanel({ summary, caption = "Filters", children }: FilterPanelProps) {
  const [open, setOpen] = useState(false);
  const panelId = useId();
  const toggleRef = useRef<HTMLButtonElement>(null);

  const done = () => {
    setOpen(false);
    // The button just pressed is gone; carry on from the one that opened the panel.
    toggleRef.current?.focus();
  };

  return (
    <div>
      <button
        ref={toggleRef}
        type="button"
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => setOpen((wasOpen) => !wasOpen)}
        className="flex min-h-11 w-full items-center gap-3 rounded-lg border border-line bg-chalk px-3 py-1.5 text-left sm:hidden"
      >
        <SlidersHorizontal className="size-5 shrink-0 text-mute" aria-hidden="true" />
        <span className="min-w-0 flex-1">
          <span className="num block text-xs text-mute">{caption}</span>
          <span className="block text-sm leading-tight font-semibold">{summary}</span>
        </span>
        <ChevronDown
          className={`size-5 shrink-0 text-mute transition-transform motion-reduce:transition-none ${open ? "rotate-180" : ""}`}
          aria-hidden="true"
        />
      </button>
      <div id={panelId} className={open ? "max-sm:mt-3" : "max-sm:hidden"}>
        {children}
        <Button type="button" onClick={done} className="mt-3 w-full sm:hidden">
          Done
        </Button>
      </div>
    </div>
  );
}
