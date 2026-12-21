/**
 * The `/api/heatmap` endpoints, prepared by the API from the synced activities. Every count covers
 * all the activities the filter picks; only the lines and squares come per map tile.
 * Dates are local calendar days ("2026-09-28").
 */

import type { GearKind } from "./gear";
import type { SportGroupId } from "../utils/sports";

/** Which activities to show; empty lists mean all of them. */
export interface HeatmapFilter {
  /** First local day, "YYYY-MM-DD"; leave out for no lower bound. */
  from?: string | undefined;
  /** Last local day, included; leave out for no upper bound. */
  to?: string | undefined;
  /** Strava's sport types, e.g. "GravelRide". */
  sportTypes: readonly string[];
  gearIds: readonly string[];
}

export interface HeatmapGear {
  id: string;
  name: string;
  kind: GearKind;
  retired: boolean;
}

export interface HeatmapBounds {
  south: number;
  west: number;
  north: number;
  east: number;
}

/** `GET /api/heatmap` */
export interface HeatmapReport {
  /** Sent along with every other request, so what they return matches this report. */
  version: string;
  /** How many activities are shown; only ones with a route (not indoor or manual ones). */
  activities: number;
  /** Metres. */
  distance: number;
  /** Activities through the busiest place: the hot end of the colour scale. */
  busiestCount: number;
  /** The box most of the routes are in; null with none. */
  bounds: HeatmapBounds | null;
  /** Every sport type in the date range, whatever the filters. */
  sportTypes: string[];
  /** All gear used in the date range, whatever the filters; most used first. */
  gear: HeatmapGear[];
  /** The sport groups shown. */
  sports: SportGroupId[];
  /** The gear shown; "" stands for activities without any. */
  gearIds: string[];
}

/** A loaded report with the filter it is for: what the map draws. */
export interface HeatmapSource {
  filter: HeatmapFilter;
  report: HeatmapReport;
}

/** Position in the usual web-map tile grid. */
export interface TileCoords {
  z: number;
  x: number;
  y: number;
}

export type HeatmapGrouping = "heat" | "none" | "sport" | "gear";

/** Lines of one colour: a heat step, a sport group, a gear id ("" for none), or "all". */
export interface HeatmapLines {
  key: string;
  /** Google-encoded polylines. */
  lines: string[];
}

/** `GET /api/heatmap/tiles/{z}/{x}/{y}`: groups in drawing order, later ones on top. */
export interface HeatmapTile {
  groups: HeatmapLines[];
}

/** A square block of map squares: its top-left one and how many along each side. */
export interface TileSquare {
  x: number;
  y: number;
  size: number;
}

/** `GET /api/heatmap/squares/{zoom}` */
export interface SquaresReport {
  count: number;
  largest: TileSquare | null;
}

/** `GET /api/heatmap/squares/{zoom}/tiles/{z}/{x}/{y}` */
export interface SquaresTile {
  /** Runs of visited squares along a row: column and row from the tile's corner, then length, one after another. */
  runs: number[];
}

/** Which ends of an activity count towards the frequent spots. */
export type SpotKind = "start" | "finish" | "both";

/** A place many activities start or finish at. */
export interface Spot {
  lat: number;
  lng: number;
  starts: number;
  finishes: number;
}

/** `GET /api/heatmap/ground`: the ground covered in a box, on a flat grid in metres. */
export interface CoveredGround {
  /** Metres per degree of longitude and latitude. */
  kx: number;
  ky: number;
  /** Edge of a cell, metres. */
  cellM: number;
  /** Column and row of every cell, one after another. */
  cells: number[];
}

/** `GET /api/heatmap/activities`: the activities through one place. */
export interface ActivitiesHere {
  count: number;
  newest: { id: number; name: string; date: string; distance: number }[];
}
