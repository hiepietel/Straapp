import { ChevronDown, Crosshair, Layers, Maximize2, Minimize2 } from "lucide-react";

export interface MapToolbarProps {
  /** The map's settings, in the element with this id. */
  optionsOpen: boolean;
  optionsId: string;
  onOptionsToggle: () => void;
  onFit?: () => void;
  isFullscreen: boolean;
  onToggleFullscreen: () => void;
}

const BUTTON = "flex min-h-11 min-w-11 items-center justify-center gap-2 rounded-md border border-line px-3 text-sm font-semibold";

// What a phone shows above a map, in one row: the settings fold away behind the first button.
export default function MapToolbar({ optionsOpen, optionsId, onOptionsToggle, onFit, isFullscreen, onToggleFullscreen }: MapToolbarProps) {
  const FullscreenIcon = isFullscreen ? Minimize2 : Maximize2;
  return (
    <div className="flex items-center gap-2 sm:hidden">
      <button type="button" aria-expanded={optionsOpen} aria-controls={optionsId} onClick={onOptionsToggle} className={`${BUTTON} mr-auto`}>
        <Layers className="size-5" aria-hidden="true" />
        Map options
        <ChevronDown
          className={`size-4 text-mute transition-transform motion-reduce:transition-none ${optionsOpen ? "rotate-180" : ""}`}
          aria-hidden="true"
        />
      </button>
      {onFit && (
        <button type="button" onClick={onFit} aria-label="Fit the map to the routes" className={BUTTON}>
          <Crosshair className="size-5" aria-hidden="true" />
        </button>
      )}
      <button
        type="button"
        onClick={onToggleFullscreen}
        aria-pressed={isFullscreen}
        aria-label={isFullscreen ? "Exit fullscreen" : "Fullscreen"}
        className={BUTTON}
      >
        <FullscreenIcon className="size-5" aria-hidden="true" />
      </button>
    </div>
  );
}
