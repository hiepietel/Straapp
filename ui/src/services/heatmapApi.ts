import { apiGet } from "./api";
import type { QueryParams } from "./api";
import { isDemo } from "./auth";
import * as demo from "./demoHeatmap";
import type {
  ActivitiesHere,
  CoveredGround,
  HeatmapBounds,
  HeatmapFilter,
  HeatmapGrouping,
  HeatmapReport,
  HeatmapSource,
  HeatmapTile,
  Spot,
  SpotKind,
  SquaresReport,
  SquaresTile,
  TileCoords,
} from "../types/heatmap";

// All prepared by the API from its database; never reaches Strava.

const filterParams = ({ from, to, sportTypes, gearIds }: HeatmapFilter): QueryParams => ({
  from,
  to,
  sportType: sportTypes,
  gearId: gearIds,
});

const sourceParams = ({ filter, report }: HeatmapSource): QueryParams => ({ ...filterParams(filter), version: report.version });

/** The totals, what there is to filter by and where the routes are. */
export async function fetchHeatmap(filter: HeatmapFilter, signal: AbortSignal): Promise<HeatmapReport> {
  if (isDemo) return demo.report(filter);
  return apiGet("/api/heatmap", filterParams(filter), signal);
}

/** The lines in one map tile, detailed enough to be drawn 512 pixels wide. */
export async function fetchHeatmapTile(
  source: HeatmapSource,
  by: HeatmapGrouping,
  { z, x, y }: TileCoords,
  signal: AbortSignal
): Promise<HeatmapTile> {
  if (isDemo) return demo.tile(source.filter, by);
  return apiGet(`/api/heatmap/tiles/${z}/${x}/${y}`, { ...sourceParams(source), by }, signal);
}

/** How many squares of a map zoom were visited, and the largest block of them. */
export async function fetchSquares(source: HeatmapSource, zoom: number, signal: AbortSignal): Promise<SquaresReport> {
  if (isDemo) return demo.squares(source.filter, zoom);
  return apiGet(`/api/heatmap/squares/${zoom}`, sourceParams(source), signal);
}

export async function fetchSquaresTile(
  source: HeatmapSource,
  zoom: number,
  coords: TileCoords,
  signal: AbortSignal
): Promise<SquaresTile> {
  if (isDemo) return demo.squaresTile(source.filter, zoom, coords);
  return apiGet(`/api/heatmap/squares/${zoom}/tiles/${coords.z}/${coords.x}/${coords.y}`, sourceParams(source), signal);
}

export interface SpotOptions {
  kind: SpotKind;
  radiusM: number;
  minCount: number;
}

/** Places where many activities start or finish, busiest first. */
export async function fetchSpots(source: HeatmapSource, options: SpotOptions, signal: AbortSignal): Promise<Spot[]> {
  if (isDemo) return demo.spots(source.filter, options);
  const { kind, radiusM, minCount } = options;
  return apiGet("/api/heatmap/spots", { ...sourceParams(source), kind, radius: radiusM, minCount }, signal);
}

/** The ground covered in a box, to tell which roads you've been on. */
export async function fetchCoveredGround(source: HeatmapSource, box: HeatmapBounds, signal: AbortSignal): Promise<CoveredGround> {
  if (isDemo) return demo.coveredGround(source.filter, box);
  const { south, west, north, east } = box;
  return apiGet("/api/heatmap/ground", { ...sourceParams(source), south, west, north, east }, signal);
}

/** The activities that passed within `toleranceM` metres of a point. */
export async function fetchActivitiesNear(
  source: HeatmapSource,
  lat: number,
  lng: number,
  toleranceM: number,
  signal: AbortSignal
): Promise<ActivitiesHere> {
  if (isDemo) return demo.activitiesNear(source.filter, lat, lng, toleranceM);
  return apiGet("/api/heatmap/activities", { ...sourceParams(source), lat, lng, tolerance: toleranceM }, signal);
}
