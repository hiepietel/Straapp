import { useLayoutEffect, useRef, useState } from "react";
import type { ReactNode } from "react";

export interface ChartTooltipProps {
  /** The point it describes, px from the chart's left edge. */
  x: number;
  /** The chart's width: the tooltip never sticks out of it. */
  width: number;
  /** Distance kept from the point. */
  gap?: number;
  top?: number;
  className?: string;
  children: ReactNode;
}

// Beside the point, on whichever side has more room. On a phone neither may have enough, and then it
// slides over the point instead of off the screen.
export default function ChartTooltip({ x, width, gap = 10, top = 0, className = "", children }: ChartTooltipProps) {
  const ref = useRef<HTMLDivElement>(null);
  const [ownWidth, setOwnWidth] = useState(0);
  // Its content changes with the point, and its width with that.
  useLayoutEffect(() => setOwnWidth(ref.current?.offsetWidth ?? 0));

  const beside = x > width / 2 ? x - gap - ownWidth : x + gap;

  return (
    <div
      ref={ref}
      className={`pointer-events-none absolute z-10 w-max rounded-md border border-line bg-chalk px-3 py-2 text-sm shadow-md ${className}`}
      style={{ top, left: Math.max(0, Math.min(beside, width - ownWidth)), maxWidth: width }}
    >
      {children}
    </div>
  );
}
