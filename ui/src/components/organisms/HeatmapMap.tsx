import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import * as L from "leaflet";
import "leaflet/dist/leaflet.css";
import Notice from "../molecules/Notice";
import HeatmapControls from "../molecules/HeatmapControls";
import HeatmapLegend from "../molecules/HeatmapLegend";
import type { AreaSurfaceStatus } from "../molecules/HeatmapLegend";
import { MAP_HEIGHTS, useHeatmapPreferences } from "../../hooks/useHeatmapPreferences";
import type { HeatColorMode } from "../../hooks/useHeatmapPreferences";
import { useLoaded } from "../../hooks/useLoaded";
import { activityHref } from "../../hooks/useRoute";
import {
  fetchActivitiesNear,
  fetchCoveredGround,
  fetchHeatmapTile,
  fetchSpots,
  fetchSquares,
  fetchSquaresTile,
} from "../../services/heatmapApi";
import { HEAT_RAMP, rampColor } from "../../utils/colorRamp";
import { DrawnTileLayer, LayerSwitch, TileCache } from "../../utils/drawnTileLayer";
import { HEAT_STEPS } from "../../utils/heatmap";
import { BIKE_OVERLAYS, getBaseLayer } from "../../utils/mapStyles";
import { fetchAreaSurfaces } from "../../utils/roadSurface";
import { fromTile, tileRing, toTile } from "../../utils/squadrats";
import { createTilePainter } from "../../utils/tilePainter";
import type { TilePainter } from "../../utils/tilePainter";
import type { AreaBounds, SurfaceWay } from "../../utils/roadSurface";
import { SURFACE_DASH } from "../../utils/routeStyling";
import { GROUPS } from "../../utils/sports";
import type { SportGroupId } from "../../utils/sports";
import { OVERFLOW_COLOR, gearMapColor } from "../../utils/gearStats";
import { formatDistance, formatShortDate } from "../../utils/format";
import { getErrorMessage } from "../../utils/errors";
import type { LatLng } from "../../utils/polyline";
import type { ActivitiesHere, HeatmapGrouping, HeatmapSource, HeatmapTile, SquaresTile } from "../../types/heatmap";

export interface HeatmapMapProps {
  /** What to draw; null until it is known. */
  source: HeatmapSource | null;
}

const FIT_PADDING: L.PointTuple = [24, 24];
/** Surfaces are only looked up this close in: further out the area holds too many roads. */
const SURFACE_MIN_ZOOM = 15;
/** How far (screen px) a click may be from a line and still pick its activity. */
const CLICK_TOLERANCE_PX = 8;

const SPORT_COLORS: Record<SportGroupId, string> = {
  run: "#eb6834",
  ride: "#2a78d6",
  walk: "#1baf7a",
  swim: "#4a3aa7",
  other: "#e87ba4",
};
const SPOT_COLOR = "#c2185b";
const SQUADRAT_COLOR = "#6d28d9";
/** Heat steps by their number, coldest first. */
const HEAT_COLORS = Object.fromEntries(
  Array.from({ length: HEAT_STEPS }, (_, step) => [String(step), rampColor(HEAT_RAMP, step / (HEAT_STEPS - 1))])
);
const GROUPINGS: Record<HeatColorMode, HeatmapGrouping> = { heat: "heat", solid: "none", sport: "sport", gear: "gear" };
/** The grid is drawn once its tiles are at least this many screen pixels wide. */
const GRID_MIN_TILE_PX = 12;

const canFullscreen = typeof document !== "undefined" && document.fullscreenEnabled;

// Leaflet takes mutable tuples; ours are read-only but otherwise the same.
const toLeaflet = (lines: readonly (readonly LatLng[])[]) => lines as unknown as L.LatLngTuple[][];

const metresPerPixel = (map: L.Map) =>
  (40_075_016.686 * Math.cos((map.getCenter().lat * Math.PI) / 180)) / 2 ** (map.getZoom() + 8);

const contains = (outer: AreaBounds, inner: L.LatLngBounds) =>
  inner.getSouth() >= outer.south && inner.getNorth() <= outer.north && inner.getWest() >= outer.west && inner.getEast() <= outer.east;

/** A small list of the activities under a click, built as DOM so names are never parsed as HTML. */
function popupContent({ count, newest }: ActivitiesHere): HTMLElement {
  const root = document.createElement("div");
  const title = document.createElement("p");
  title.className = "font-semibold mb-1";
  title.textContent = count === 1 ? "1 activity here" : `${count.toLocaleString()} activities here`;
  root.append(title);

  const list = document.createElement("ul");
  list.className = "space-y-0.5";
  for (const route of newest) {
    const item = document.createElement("li");
    const link = document.createElement("a");
    link.href = activityHref(route.id);
    link.textContent = route.name || "Untitled";
    link.className = "font-semibold";
    const meta = document.createElement("span");
    meta.className = "text-mute";
    meta.textContent = ` · ${formatShortDate(route.date)} · ${formatDistance(route.distance)}`;
    item.append(link, meta);
    list.append(item);
  }
  root.append(list);
  if (count > newest.length) {
    const more = document.createElement("p");
    more.className = "text-mute mt-1";
    more.textContent = `and ${(count - newest.length).toLocaleString()} more`;
    root.append(more);
  }
  return root;
}

/** What the click popup says when the activities couldn't be loaded. */
function popupError(message: string, onRetry: () => void): HTMLElement {
  const root = document.createElement("div");
  const text = document.createElement("p");
  text.className = "text-alert mb-1";
  text.textContent = `Couldn't load the activities here: ${message}`;
  const retry = document.createElement("button");
  retry.type = "button";
  retry.className = "font-semibold underline";
  retry.textContent = "Try again";
  retry.addEventListener("click", onRetry);
  root.append(text, retry);
  return root;
}

// Every route on one map: coloured by how often you've been there, or by colour, sport or gear,
// with optional road surfaces, cycling overlays and the places you usually start and finish.
// The lines come from the API tile by tile, only for the area in view, and are drawn by a worker.
export default function HeatmapMap({ source }: HeatmapMapProps) {
  const frameRef = useRef<HTMLDivElement>(null);
  const containerRef = useRef<HTMLDivElement>(null);
  const mapRef = useRef<L.Map | null>(null);
  const painterRef = useRef<TilePainter | null>(null);
  const routeLayersRef = useRef<LayerSwitch<HeatmapTile> | null>(null);
  const squareLayersRef = useRef<LayerSwitch<SquaresTile> | null>(null);
  const surfaceRendererRef = useRef<L.Canvas | null>(null);
  const [prefs, setPrefs] = useHeatmapPreferences();
  const [isFullscreen, setIsFullscreen] = useState(false);

  // Latest source for the fit button and click handler, without making them rebuild on every filter.
  const sourceRef = useRef(source);
  sourceRef.current = source;

  const fit = useCallback(() => {
    const map = mapRef.current;
    const bounds = sourceRef.current?.report.bounds;
    if (map && bounds) {
      map.fitBounds(
        [
          [bounds.south, bounds.west],
          [bounds.north, bounds.east],
        ],
        { padding: FIT_PADDING }
      );
    }
  }, []);

  // The map itself, once.
  useEffect(() => {
    if (!containerRef.current) return;
    const map = L.map(containerRef.current, { center: [50, 10], zoom: 4 });
    mapRef.current = map;
    // Lines on canvases in their own panes, under markers: road surfaces go over the routes they describe.
    // Visited tiles go under everything else drawn on the map.
    map.createPane("squadrats").style.zIndex = "380";
    map.createPane("squadrat-lines").style.zIndex = "381";
    map.createPane("routes").style.zIndex = "390";
    map.createPane("surfaces").style.zIndex = "395";
    const painter = createTilePainter();
    painterRef.current = painter;
    routeLayersRef.current = new LayerSwitch(map);
    squareLayersRef.current = new LayerSwitch(map);
    surfaceRendererRef.current = L.canvas({ pane: "surfaces" });
    const raf = requestAnimationFrame(() => map.invalidateSize());
    return () => {
      cancelAnimationFrame(raf);
      map.remove();
      painter.close();
      mapRef.current = null;
      painterRef.current = null;
      routeLayersRef.current = null;
      squareLayersRef.current = null;
      surfaceRendererRef.current = null;
    };
  }, []);

  // Frame the routes when a new date range arrives (and the first time), not when another filter changes.
  const fitKey = source && `${source.filter.from ?? ""}/${source.filter.to ?? ""}`;
  useEffect(() => {
    fit();
  }, [fitKey, fit]);

  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;
    const { url, attribution, maxZoom, maxNativeZoom, subdomains } = getBaseLayer(prefs.baseLayer);
    const tiles = L.tileLayer(url, {
      attribution,
      maxZoom,
      ...(maxNativeZoom && { maxNativeZoom }),
      ...(subdomains && { subdomains }),
    }).addTo(map);
    map.setMaxZoom(maxZoom);
    return () => {
      tiles.remove();
    };
  }, [prefs.baseLayer]);

  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;
    const layers = prefs.bikeOverlays.map((id, i) => {
      const { url, attribution, maxZoom, ...rest } = BIKE_OVERLAYS[id];
      const subdomains = "subdomains" in rest ? rest.subdomains : undefined;
      return L.tileLayer(url, { attribution, maxZoom, zIndex: 2 + i, ...(subdomains && { subdomains }) }).addTo(map);
    });
    return () => layers.forEach((layer) => layer.remove());
  }, [prefs.bikeOverlays]);

  // Colour groups for "by sport" / "by gear", for the lines and the legend: each with its key in the tiles.
  const groups = useMemo(() => {
    if (!source) return null;
    const { sports, gear, gearIds } = source.report;
    if (prefs.colorMode === "sport") {
      return (Object.keys(GROUPS) as SportGroupId[])
        .filter((id) => sports.includes(id))
        .map((id) => ({ key: id as string, label: GROUPS[id].label, color: SPORT_COLORS[id] }));
    }
    if (prefs.colorMode === "gear") {
      // Ranked before filtering, so each keeps its colour whatever is filtered.
      const known = gear
        .map((g, rank) => ({ key: g.id, label: g.name, color: gearMapColor(rank) }))
        .filter((g) => gearIds.includes(g.key));
      return gearIds.includes("") ? [...known, { key: "", label: "No gear", color: OVERFLOW_COLOR }] : known;
    }
    return null;
  }, [prefs.colorMode, source]);

  const colors = useMemo<Record<string, string>>(() => {
    if (prefs.colorMode === "heat") return HEAT_COLORS;
    if (prefs.colorMode === "solid") return { all: prefs.lineColor };
    return Object.fromEntries((groups ?? []).map((g) => [g.key, g.color]));
  }, [prefs.colorMode, prefs.lineColor, groups]);

  // The lines. Tiles already fetched are remembered until the filter or grouping changes, so changing
  // a colour or going back to where you were asks for nothing.
  const [routesError, setRoutesError] = useState<string | null>(null);
  const grouping = GROUPINGS[prefs.colorMode];
  const routeTiles = useMemo(
    () => source && new TileCache((coords, signal) => fetchHeatmapTile(source, grouping, coords, signal)),
    [source, grouping]
  );
  useEffect(() => {
    const layers = routeLayersRef.current;
    const painter = painterRef.current;
    if (!layers || !painter || !routeTiles) return;
    layers.show(
      new DrawnTileLayer({
        pane: "routes",
        cache: routeTiles,
        painter,
        drawing: ({ groups: lines }, coords) => ({
          kind: "lines",
          coords,
          groups: lines,
          colors,
          width: prefs.lineWidth,
          opacity: grouping === "heat" ? 0.9 : 0.8,
        }),
        onError: setRoutesError,
      })
    );
  }, [routeTiles, grouping, colors, prefs.lineWidth]);

  // Road surfaces: every road in view from OpenStreetMap, fetched as the map settles, for a
  // somewhat larger area so small pans don't ask again.
  const [surface, setSurface] = useState<{ area: AreaBounds; ways: SurfaceWay[] } | null>(null);
  const [surfaceStatus, setSurfaceStatus] = useState<AreaSurfaceStatus>("off");
  const [surfaceError, setSurfaceError] = useState<string | null>(null);
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !prefs.showSurface) {
      setSurfaceStatus("off");
      return;
    }

    let controller: AbortController | null = null;
    let timer: ReturnType<typeof setTimeout> | undefined;
    let cached: AreaBounds | null = surface?.area ?? null;

    const update = () => {
      clearTimeout(timer);
      if (map.getZoom() < SURFACE_MIN_ZOOM) {
        controller?.abort();
        setSurfaceStatus("zoom");
        return;
      }
      const view = map.getBounds();
      if (cached && contains(cached, view)) {
        setSurfaceStatus("ready");
        return;
      }
      timer = setTimeout(() => {
        const padded = view.pad(0.3);
        const area = { south: padded.getSouth(), west: padded.getWest(), north: padded.getNorth(), east: padded.getEast() };
        controller?.abort();
        const current = new AbortController();
        controller = current;
        setSurfaceStatus("loading");
        setSurfaceError(null);
        fetchAreaSurfaces(area, current.signal).then(
          (ways) => {
            cached = area;
            setSurface({ area, ways });
            setSurfaceStatus("ready");
          },
          (err: unknown) => {
            if (current.signal.aborted) return;
            setSurfaceError(getErrorMessage(err));
            setSurfaceStatus("error");
          }
        );
      }, 400);
    };

    update();
    map.on("moveend", update);
    return () => {
      map.off("moveend", update);
      clearTimeout(timer);
      controller?.abort();
    };
    // `surface` is read once to start from what's already loaded, not as a trigger.
  }, [prefs.showSurface]);

  const loadGround = useMemo(
    () =>
      prefs.showSurface && source && surface
        ? (signal: AbortSignal) => fetchCoveredGround(source, surface.area, signal)
        : null,
    [prefs.showSurface, source, surface]
  );
  const ground = useLoaded(loadGround);

  // Only the roads you've been on, and only the ones worth pointing out: paved is the default.
  useEffect(() => {
    const map = mapRef.current;
    const renderer = surfaceRendererRef.current;
    if (!map || !renderer || !prefs.showSurface || !surface || !ground.data) return;
    const { kx, ky, cellM, cells } = ground.data;
    const columns = new Map<number, Set<number>>();
    for (let i = 0; i < cells.length; i += 2) {
      const column = columns.get(cells[i]!);
      if (column) column.add(cells[i + 1]!);
      else columns.set(cells[i]!, new Set([cells[i + 1]!]));
    }
    const isCovered = (lat: number, lng: number) =>
      columns.get(Math.floor((lng * kx) / cellM))?.has(Math.floor((lat * ky) / cellM)) ?? false;

    const ink = prefs.baseLayer === "satellite" ? "#f7f8f8" : "#1b2125";
    const lines: Record<"unpaved" | "unknown", LatLng[][]> = { unpaved: [], unknown: [] };
    for (const way of surface.ways) {
      if (way.surface === "paved") continue;
      // Split into the stretches you actually travelled, segment by segment.
      let run: LatLng[] = [];
      for (let i = 0; i < way.points.length - 1; i++) {
        const [aLat, aLng] = way.points[i]!;
        const [bLat, bLng] = way.points[i + 1]!;
        if (isCovered((aLat + bLat) / 2, (aLng + bLng) / 2)) {
          if (run.length === 0) run.push(way.points[i]!);
          run.push(way.points[i + 1]!);
        } else if (run.length) {
          lines[way.surface].push(run);
          run = [];
        }
      }
      if (run.length) lines[way.surface].push(run);
    }

    const layers = (["unpaved", "unknown"] as const)
      .filter((s) => lines[s].length)
      .map((s) =>
        L.polyline(toLeaflet(lines[s]), {
          renderer,
          color: ink,
          weight: Math.max(2, prefs.lineWidth - 1),
          dashArray: SURFACE_DASH[s],
          lineCap: s === "unpaved" ? "butt" : "round",
          interactive: false,
        })
      );
    const group = L.layerGroup(layers).addTo(map);
    return () => {
      group.remove();
    };
  }, [surface, ground.data, prefs.showSurface, prefs.baseLayer, prefs.lineWidth]);

  // Squadrats: every visited tile filled in, the largest square outlined, and the grid.
  const [squaresError, setSquaresError] = useState<string | null>(null);
  const squadratZoom = prefs.squadratZoom;
  const squareTiles = useMemo(
    () =>
      source && squadratZoom !== null
        ? new TileCache((coords, signal) => fetchSquaresTile(source, squadratZoom, coords, signal))
        : null,
    [source, squadratZoom]
  );
  useEffect(() => {
    const layers = squareLayersRef.current;
    const painter = painterRef.current;
    if (!layers || !painter) return;
    layers.show(
      squareTiles && squadratZoom !== null
        ? new DrawnTileLayer({
            pane: "squadrats",
            cache: squareTiles,
            painter,
            drawing: ({ runs }, { z }) => ({
              kind: "squares",
              perSide: Math.max(1, 2 ** (squadratZoom - z)),
              runs,
              color: SQUADRAT_COLOR,
              opacity: 0.28,
            }),
            onError: setSquaresError,
          })
        : null
    );
  }, [squareTiles, squadratZoom]);

  const loadSquadrats = useMemo(
    () =>
      source && squadratZoom !== null
        ? async (signal: AbortSignal) => ({ zoom: squadratZoom, ...(await fetchSquares(source, squadratZoom, signal)) })
        : null,
    [source, squadratZoom]
  );
  const squadrats = useLoaded(loadSquadrats);
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !squadrats.data) return;
    const renderer = L.canvas({ pane: "squadrat-lines" });
    const { zoom, largest } = squadrats.data;
    const layers: L.Layer[] = [];
    if (largest && largest.size > 1) {
      layers.push(
        L.polygon(toLeaflet([tileRing(largest.x, largest.y, zoom, largest.size)]), {
          renderer,
          pane: "squadrat-lines",
          color: SQUADRAT_COLOR,
          weight: 3,
          fill: false,
          interactive: false,
        })
      );
    }
    const group = L.layerGroup(layers).addTo(map);

    // The grid, for the area in view, once tiles are big enough on screen to tell apart.
    const grid = L.layerGroup().addTo(map);
    const drawGrid = () => {
      grid.clearLayers();
      if (256 / 2 ** (zoom - map.getZoom()) < GRID_MIN_TILE_PX) return;
      const view = map.getBounds();
      const [x0, y0] = toTile(view.getNorth(), view.getWest(), zoom);
      const [x1, y1] = toTile(view.getSouth(), view.getEast(), zoom);
      const lines: LatLng[][] = [];
      for (let x = Math.floor(x0); x <= Math.ceil(x1); x++) {
        lines.push([fromTile(x, Math.floor(y0), zoom), fromTile(x, Math.ceil(y1), zoom)]);
      }
      for (let y = Math.floor(y0); y <= Math.ceil(y1); y++) {
        lines.push([fromTile(Math.floor(x0), y, zoom), fromTile(Math.ceil(x1), y, zoom)]);
      }
      grid.addLayer(
        L.polyline(toLeaflet(lines), { renderer, color: SQUADRAT_COLOR, weight: 1, opacity: 0.45, interactive: false })
      );
    };
    drawGrid();
    map.on("moveend", drawGrid);

    return () => {
      map.off("moveend", drawGrid);
      group.remove();
      grid.remove();
      renderer.remove();
    };
  }, [squadrats.data]);

  // Frequent start and finish spots.
  const loadSpots = useMemo(
    () =>
      source && prefs.showSpots
        ? (signal: AbortSignal) =>
            fetchSpots(source, { kind: prefs.spotKind, radiusM: prefs.spotRadius, minCount: prefs.spotMinCount }, signal)
        : null,
    [source, prefs.showSpots, prefs.spotKind, prefs.spotRadius, prefs.spotMinCount]
  );
  const spots = useLoaded(loadSpots);
  useEffect(() => {
    const map = mapRef.current;
    if (!map || !spots.data?.length) return;
    // On a canvas: with a small radius there can be thousands.
    const renderer = L.canvas();
    const markers = spots.data.map((spot) => {
      const count = spot.starts + spot.finishes;
      const parts = [
        spot.starts && `${spot.starts} ${spot.starts === 1 ? "start" : "starts"}`,
        spot.finishes && `${spot.finishes} ${spot.finishes === 1 ? "finish" : "finishes"}`,
      ].filter(Boolean);
      return L.circleMarker([spot.lat, spot.lng], {
        renderer,
        radius: Math.min(24, 5 + 2 * Math.sqrt(count)),
        color: "#ffffff",
        weight: 2,
        fillColor: SPOT_COLOR,
        fillOpacity: 0.85,
        bubblingMouseEvents: false,
      }).bindTooltip(parts.join(" · "));
    });
    const group = L.layerGroup(markers).addTo(map);
    return () => {
      group.remove();
      renderer.remove();
    };
  }, [spots.data]);

  // A click lists the activities that went through there.
  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;
    let request: AbortController | null = null;
    const onClick = (e: L.LeafletMouseEvent) => {
      const shown = sourceRef.current;
      if (!shown) return;
      request?.abort();
      const current = new AbortController();
      request = current;
      const popup = (content: HTMLElement) => L.popup({ maxWidth: 320 }).setLatLng(e.latlng).setContent(content).openOn(map);
      fetchActivitiesNear(shown, e.latlng.lat, e.latlng.lng, CLICK_TOLERANCE_PX * metresPerPixel(map), current.signal).then(
        (here) => {
          if (!current.signal.aborted && here.count > 0) popup(popupContent(here));
        },
        (err: unknown) => {
          if (!current.signal.aborted) popup(popupError(getErrorMessage(err), () => onClick(e)));
        }
      );
    };
    map.on("click", onClick);
    return () => {
      map.off("click", onClick);
      request?.abort();
    };
  }, []);

  // Track fullscreen from the browser's own event, so Esc (which never reaches React) is covered.
  useEffect(() => {
    const onChange = () => setIsFullscreen(document.fullscreenElement === frameRef.current);
    document.addEventListener("fullscreenchange", onChange);
    return () => document.removeEventListener("fullscreenchange", onChange);
  }, []);

  // Any change of size: let Leaflet re-measure, keeping the same centre.
  useEffect(() => {
    const raf = requestAnimationFrame(() => mapRef.current?.invalidateSize());
    return () => cancelAnimationFrame(raf);
  }, [isFullscreen, prefs.height]);

  const toggleFullscreen = useCallback(() => {
    if (document.fullscreenElement) {
      void document.exitFullscreen();
    } else {
      frameRef.current?.requestFullscreen().catch(() => {
        // Refused (e.g. blocked by a permissions policy): the map just stays inline.
      });
    }
  }, []);

  // Anything that didn't load leaves a gap in the map: say so, and offer to load just that again.
  const loadError = routesError ?? squaresError ?? squadrats.error ?? spots.error ?? ground.error;
  const retry = () => {
    if (routesError) routeLayersRef.current?.current?.retryFailed();
    if (squaresError) squareLayersRef.current?.current?.retryFailed();
    [squadrats, spots, ground].filter((loaded) => loaded.error).forEach((loaded) => loaded.retry());
  };

  const heightClass = MAP_HEIGHTS[prefs.height] ?? MAP_HEIGHTS[1];

  return (
    <div
      ref={frameRef}
      className={`flex flex-col overflow-hidden bg-chalk ${isFullscreen ? "size-full" : "rounded-lg border border-line"}`}
    >
      <HeatmapControls
        prefs={prefs}
        onChange={setPrefs}
        onFit={fit}
        isFullscreen={isFullscreen}
        onToggleFullscreen={canFullscreen ? toggleFullscreen : undefined}
      />
      {loadError && (
        <Notice tone="error" actionLabel="Try again" onAction={retry}>
          Part of the map couldn't be loaded: {loadError}
        </Notice>
      )}
      {/* Sizing lives on this wrapper: Leaflet adds its own classes to the map container. */}
      <div className={`relative ${isFullscreen ? "min-h-0 flex-1" : `${heightClass} min-h-80`}`}>
        <div ref={containerRef} className="size-full" aria-label="Map of every route" />
        <HeatmapLegend
          heat={source && prefs.colorMode === "heat" ? { ramp: HEAT_RAMP, max: source.report.busiestCount } : null}
          groups={groups?.map(({ label, color }) => ({ label, color })) ?? null}
          surfaceStatus={surfaceStatus}
          surfaceError={surfaceError}
          showSpots={prefs.showSpots && !!spots.data?.length}
          spotColor={SPOT_COLOR}
          squadrats={
            squadrats.data && {
              label:
                squadrats.data.zoom === 14
                  ? "Squadrats"
                  : squadrats.data.zoom === 17
                    ? "Squadratinhos"
                    : `Zoom ${squadrats.data.zoom} tiles`,
              color: SQUADRAT_COLOR,
              count: squadrats.data.count,
              largest: squadrats.data.largest?.size ?? 0,
            }
          }
        />
      </div>
    </div>
  );
}
