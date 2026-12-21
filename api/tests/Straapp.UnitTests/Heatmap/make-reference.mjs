// Writes reference.json: made-up routes with every figure the heatmap shows for them, worked out by the web app's own
// code (ui/src/utils), which did all the counting before the API took over and still does in demo mode.
// HeatmapReferenceTests checks that the API comes to the same results.
//   node api/tests/Straapp.UnitTests/Heatmap/make-reference.mjs      (Node 22.18 or newer)
import { writeFileSync } from "node:fs";
import * as heat from "../../../../ui/src/utils/heatmap.ts";
import { decodePolyline, encodePolyline } from "../../../../ui/src/utils/polyline.ts";
import { largestSquare, visitedTiles } from "../../../../ui/src/utils/squadrats.ts";

let seed = 7;
function random() {
  seed = (seed + 0x6d2b79f5) | 0;
  let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
}
const pick = (items) => items[Math.floor(random() * items.length)];

// Walks over a street grid from one of a few made-up homes, with a little GPS noise.
const HOMES = [[52, 0], [52, 0], [52, 0], [52.05, 0.1], [-33, -70]];
const routes = Array.from({ length: 90 }, (_, i) => {
  const [lat, lng] = pick(HOMES);
  let x = 0;
  let y = 0;
  const points = [];
  const legs = 10 + Math.floor(random() * 30);
  for (let leg = 0; leg <= legs; leg++) {
    points.push([lat + (y * 300 + random() * 12) / 110_540, lng + (x * 400 + random() * 12) / 68_000]);
    if (random() < 0.6) x += random() < 0.7 ? 1 : -1;
    else y += random() < 0.7 ? 1 : -1;
  }
  // A GPS glitch: a jump far too long to count as ground covered.
  if (i === 40) points.push([lat + 1, lng + 1]);
  const sportType = pick(["Ride", "Ride", "GravelRide", "Run", "Hike"]);
  return {
    id: 1000 + i,
    sportType,
    date: new Date(Date.UTC(2024, 0, 1 + i * 8)).toISOString().slice(0, 10),
    distance: Math.round(random() * 500_000) / 10,
    gearId: sportType.endsWith("Ride") ? pick(["b1", "b2", null]) : null,
    polyline: encodePolyline(points),
  };
});

const FILTERS = [
  {},
  { from: "2024-06-01", to: "2025-03-31" },
  { sportTypes: ["Ride", "GravelRide"] },
  { gearIds: ["b2"] },
  { from: "2024-09-01", sportTypes: ["Ride", "Run"], gearIds: ["b1"] },
  { from: "2030-01-01" },
];

const cases = FILTERS.map((filter) => {
  const { from, to, sportTypes = [], gearIds = [] } = filter;
  const shown = routes.filter(
    (r) =>
      (!from || r.date >= from) &&
      (!to || r.date <= to) &&
      (!sportTypes.length || sportTypes.includes(r.sportType)) &&
      (!gearIds.length || gearIds.includes(r.gearId))
  );
  const points = shown.map((r) => decodePolyline(r.polyline));
  const projection = heat.projectionFor(points);
  const grid = heat.buildHeatGrid(points, projection);
  const middles = points.map((p) => p.slice(1).map((b, i) => [(p[i][0] + b[0]) / 2, (p[i][1] + b[1]) / 2]));
  const counts = middles.map((m) => m.map(([lat, lng]) => grid.countAt(lat, lng)));
  return {
    filter,
    ids: shown.map((r) => r.id),
    distance: shown.reduce((sum, r) => sum + r.distance, 0),
    busiest: grid.max,
    bounds: heat.coreBounds(points)?.flat() ?? null,
    // Per route, per segment: activities through its middle, and the colour step it is drawn in.
    counts,
    steps: counts.map((c) => c.map((n) => Math.round(heat.heatFraction(n, grid.max) * (heat.HEAT_STEPS - 1)))),
    squares: [12, 14, 17].map((zoom) => {
      const tiles = visitedTiles(points, zoom);
      return { zoom, count: tiles.size, largest: largestSquare(tiles) };
    }),
    spots: ["start", "finish", "both"].map((kind) => ({
      kind,
      radiusM: 200,
      minCount: 2,
      found: heat.frequentSpots(points, projection, { kind, radiusM: 200, minCount: 2 }),
    })),
    near: [[52, 0], [52.0055, 0.006], [52.06, 0.118], [-32.99, -69.99], [10, 10]].map(([lat, lng]) => ({
      lat,
      lng,
      toleranceM: 60,
      ids: heat.routesNear(points, [lat, lng], 60).map((i) => shown[i].id),
    })),
  };
});

writeFileSync(new URL("reference.json", import.meta.url), JSON.stringify({ routes, cases }) + "\n");
