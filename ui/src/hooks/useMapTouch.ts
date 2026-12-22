import { useEffect, useState } from "react";
import type { RefObject } from "react";
import type * as L from "leaflet";

const HINT_MS = 1200;

/**
 * Fits a map to a touch screen. One finger on a map inside the page scrolls the page (so it is never stuck on the
 * map) and two move the map. While the map has the whole screen, one finger moves it as usual.
 * True for a moment after one finger tried to move it, to say how it's done.
 * `built` changes whenever the map is made anew.
 */
export function useMapTouch(mapRef: RefObject<L.Map | null>, isFullscreen: boolean, built?: unknown): boolean {
  const [hint, setHint] = useState(false);

  useEffect(() => {
    const map = mapRef.current;
    if (!map || !window.matchMedia("(pointer: coarse)").matches) return;
    // Within reach of a thumb, and clear of the popups, which on a phone fill the map's width.
    map.zoomControl.setPosition("bottomright");
    if (isFullscreen) return;

    let timer: ReturnType<typeof setTimeout> | undefined;
    const onTouchMove = (e: TouchEvent) => {
      clearTimeout(timer);
      setHint(e.touches.length === 1);
      timer = setTimeout(() => setHint(false), HINT_MS);
    };
    const container = map.getContainer();
    // Leaflet then leaves one-finger gestures to the browser, but still follows a pinch, sideways too.
    map.dragging.disable();
    container.addEventListener("touchmove", onTouchMove, { passive: true });
    return () => {
      container.removeEventListener("touchmove", onTouchMove);
      clearTimeout(timer);
      setHint(false);
      if (mapRef.current === map) map.dragging.enable();
    };
  }, [mapRef, isFullscreen, built]);

  return hint;
}
