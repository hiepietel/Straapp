import { useEffect, useRef } from "react";
import type { PointerEvent, RefObject } from "react";

/**
 * Reading a chart with a mouse or a finger: `onMove` gets the position in px from the chart's left
 * edge, `onLeave` means nothing is being read any more. After a tap the values stay until the next
 * tap elsewhere, as a finger has to leave the screen before they can be seen.
 */
export function useChartPointer(chartRef: RefObject<HTMLElement | null>, onMove: (x: number) => void, onLeave: () => void) {
  const leave = useRef(onLeave);
  leave.current = onLeave;

  useEffect(() => {
    const onTap = (e: globalThis.PointerEvent) => {
      if (e.pointerType === "touch" && !chartRef.current?.contains(e.target as Node)) leave.current();
    };
    // Capturing, so that a chart tapped next (they can share a position) sets its own afterwards.
    document.addEventListener("pointerdown", onTap, true);
    return () => document.removeEventListener("pointerdown", onTap, true);
  }, [chartRef]);

  const move = (e: PointerEvent) => {
    const rect = chartRef.current?.getBoundingClientRect();
    if (rect) onMove(e.clientX - rect.left);
  };

  return {
    onPointerDown: move,
    onPointerMove: move,
    onPointerLeave: (e: PointerEvent) => {
      if (e.pointerType !== "touch") onLeave();
    },
    // The finger turned out to be scrolling the page.
    onPointerCancel: onLeave,
  };
}
