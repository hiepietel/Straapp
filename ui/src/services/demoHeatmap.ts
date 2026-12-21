/*
 * The heatmap endpoints for demo mode: the same answers, worked out in the browser from the made-up
 * activities. There are only a few dozen, so tiles simply hold every line and nothing is cut to size.
 */

import { mockActivities } from "./mockActivities";
import type { SpotOptions } from "./heatmapApi";
import {
  HEAT_CELL_M,
  HEAT_STEPS,
  buildHeatGrid,
  coreBounds,
  frequentSpots,
  heatRuns,
  projectionFor,
  routesNear,
} from "../utils/heatmap";
import { decodePolyline, encodePolyline } from "../utils/polyline";
import type { LatLng } from "../utils/polyline";
import { getGroup } from "../utils/sports";
import { largestSquare, tileOf, visitedTiles } from "../utils/squadrats";
import type {
  ActivitiesHere,
  CoveredGround,
  HeatmapBounds,
  HeatmapFilter,
  HeatmapGrouping,
  HeatmapReport,
  HeatmapTile,
  Spot,
  SquaresReport,
  SquaresTile,
  TileCoords,
} from "../types/heatmap";

// Oldest first, like the API.
const allRoutes = mockActivities
  .filter((a) => a.map?.summary_polyline)
  .map((a) => ({
    id: a.id,
    name: a.name,
    sportType: a.sport_type ?? a.type ?? "Other",
    sport: getGroup(a),
    date: a.start_date_local.slice(0, 10),
    distance: a.distance,
    gearId: a.gear_id ?? null,
    points: decodePolyline(a.map!.summary_polyline!),
  }))
  .filter((r) => r.points.length >= 2)
  .reverse();

function select({ from, to, sportTypes, gearIds }: HeatmapFilter) {
  const inRange = allRoutes.filter((r) => (!from || r.date >= from) && (!to || r.date <= to));
  // A choice that isn't in this date range is ignored, not applied.
  const sports = new Set(sportTypes.filter((t) => inRange.some((r) => r.sportType === t)));
  const gear = new Set(gearIds.filter((g) => inRange.some((r) => r.gearId === g)));
  const shown = inRange.filter(
    (r) => (sports.size === 0 || sports.has(r.sportType)) && (gear.size === 0 || (r.gearId !== null && gear.has(r.gearId)))
  );
  const points = shown.map((r) => r.points);
  const projection = projectionFor(points);
  return { inRange, shown, points, projection, grid: buildHeatGrid(points, projection) };
}

const unique = <T,>(values: readonly T[]): T[] => [...new Set(values)];

export function report(filter: HeatmapFilter): HeatmapReport {
  const { inRange, shown, points, grid } = select(filter);
  const bounds = coreBounds(points);
  return {
    version: "demo",
    activities: shown.length,
    distance: shown.reduce((sum, r) => sum + r.distance, 0),
    busiestCount: grid.max,
    bounds: bounds && { south: bounds[0][0], west: bounds[0][1], north: bounds[1][0], east: bounds[1][1] },
    sportTypes: unique(inRange.map((r) => r.sportType)),
    gear: unique(inRange.flatMap((r) => (r.gearId ? [r.gearId] : []))).map((id) => ({
      id,
      name: id.startsWith("b") ? `Demo bike ${id.slice(1)}` : `Demo shoes ${id.slice(1)}`,
      kind: id.startsWith("b") ? "bike" : "shoes",
      retired: false,
    })),
    sports: unique(shown.map((r) => r.sport)),
    gearIds: unique(shown.map((r) => r.gearId ?? "")),
  };
}

export function tile(filter: HeatmapFilter, by: HeatmapGrouping): HeatmapTile {
  const { shown, points, grid } = select(filter);
  if (by === "heat") {
    const runs = heatRuns(points, grid);
    return { groups: Array.from({ length: HEAT_STEPS }, (_, step) => ({ key: String(step), lines: runs[step]!.map(encodePolyline) })) };
  }
  const groups = new Map<string, LatLng[][]>();
  for (const r of shown) {
    const key = by === "sport" ? r.sport : by === "gear" ? (r.gearId ?? "") : "all";
    groups.set(key, [...(groups.get(key) ?? []), r.points]);
  }
  return {
    groups: [...groups]
      .sort(([, a], [, b]) => b.length - a.length)
      .map(([key, lines]) => ({ key, lines: lines.map(encodePolyline) })),
  };
}

export function squares(filter: HeatmapFilter, zoom: number): SquaresReport {
  const tiles = visitedTiles(select(filter).points, zoom);
  return { count: tiles.size, largest: largestSquare(tiles) };
}

export function squaresTile(filter: HeatmapFilter, zoom: number, { z, x, y }: TileCoords): SquaresTile {
  const scale = 2 ** (zoom - z);
  const [left, top] = [Math.floor(x * scale), Math.floor(y * scale)];
  const side = Math.max(1, scale);
  const runs = [...visitedTiles(select(filter).points, zoom)]
    .map(tileOf)
    .filter(([sx, sy]) => sx >= left && sx < left + side && sy >= top && sy < top + side)
    .flatMap(([sx, sy]) => [sx - left, sy - top, 1]);
  return { runs };
}

export function spots(filter: HeatmapFilter, options: SpotOptions): Spot[] {
  const { points, projection } = select(filter);
  return frequentSpots(points, projection, options);
}

export function coveredGround(filter: HeatmapFilter, { south, west, north, east }: HeatmapBounds): CoveredGround {
  const { projection, grid } = select(filter);
  const { kx, ky } = projection;
  const cells: number[] = [];
  for (let cx = Math.floor((west * kx) / HEAT_CELL_M); cx <= Math.floor((east * kx) / HEAT_CELL_M); cx++) {
    for (let cy = Math.floor((south * ky) / HEAT_CELL_M); cy <= Math.floor((north * ky) / HEAT_CELL_M); cy++) {
      if (grid.countAt(((cy + 0.5) * HEAT_CELL_M) / ky, ((cx + 0.5) * HEAT_CELL_M) / kx) > 0) cells.push(cx, cy);
    }
  }
  return { kx, ky, cellM: HEAT_CELL_M, cells };
}

export function activitiesNear(filter: HeatmapFilter, lat: number, lng: number, toleranceM: number): ActivitiesHere {
  const { shown, points } = select(filter);
  const hits = routesNear(points, [lat, lng], toleranceM)
    .map((i) => shown[i]!)
    .reverse();
  return { count: hits.length, newest: hits.slice(0, 8).map(({ id, name, date, distance }) => ({ id, name, date, distance })) };
}
