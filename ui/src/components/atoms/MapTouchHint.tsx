/** Laid over a map that one finger scrolls past, when one finger tries to move it. */
export default function MapTouchHint() {
  return (
    <p
      aria-hidden="true"
      className="pointer-events-none absolute inset-0 z-[1000] flex items-center justify-center bg-scrim/50 p-6 text-center font-semibold text-white"
    >
      Use two fingers to move the map
    </p>
  );
}
