import { useCallback, useEffect, useState } from "react";
import type { RefObject } from "react";

// Safari on iPhone has no Fullscreen API for ordinary elements: there the element covers the page instead.
const isSupported = typeof document !== "undefined" && document.fullscreenEnabled;

/** Lets an element take the whole screen. Give it `className`, which says how it is laid out while it does. */
export function useFullscreen(ref: RefObject<HTMLElement | null>): {
  isFullscreen: boolean;
  toggle: () => void;
  className: string;
} {
  const [isFullscreen, setIsFullscreen] = useState(false);

  // Track fullscreen from the browser's own event, so Esc (which never reaches React) is covered.
  useEffect(() => {
    if (!isSupported) return;
    const onChange = () => setIsFullscreen(document.fullscreenElement === ref.current);
    document.addEventListener("fullscreenchange", onChange);
    return () => document.removeEventListener("fullscreenchange", onChange);
  }, [ref]);

  // Covering the page: do what the browser would have done.
  useEffect(() => {
    if (isSupported || !isFullscreen) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") setIsFullscreen(false);
    };
    document.addEventListener("keydown", onKey);
    document.body.style.overflow = "hidden";
    return () => {
      document.removeEventListener("keydown", onKey);
      document.body.style.overflow = "";
    };
  }, [isFullscreen]);

  const toggle = useCallback(() => {
    if (!isSupported) {
      setIsFullscreen((on) => !on);
    } else if (document.fullscreenElement) {
      void document.exitFullscreen();
    } else {
      ref.current?.requestFullscreen().catch(() => {
        // Refused (e.g. blocked by a permissions policy): the element just stays inline.
      });
    }
  }, [ref]);

  const className = !isFullscreen
    ? ""
    : `pt-[env(safe-area-inset-top)] pb-[env(safe-area-inset-bottom)] ${isSupported ? "size-full" : "fixed inset-0 z-[1250]"}`;

  return { isFullscreen, toggle, className };
}
