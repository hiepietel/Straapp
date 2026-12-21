import { decodePolyline } from "./polyline";
import { toTile } from "./squadrats";
import type { HeatmapLines, TileCoords } from "../types/heatmap";

/** Pixels along each side of a map tile, before the screen's pixel density. */
export const TILE_SIZE = 512;

/** One tile to draw: everything it takes, so it can be handed to a worker. */
export type TileDrawing =
  | {
      kind: "lines";
      coords: TileCoords;
      /** In drawing order. */
      groups: HeatmapLines[];
      /** Per group key. */
      colors: Record<string, string>;
      width: number;
      opacity: number;
    }
  | {
      kind: "squares";
      /** How many squares fit along the tile's side. */
      perSide: number;
      /** Column, row and length of each run of squares, one after another. */
      runs: number[];
      color: string;
      opacity: number;
    };

type Context = CanvasRenderingContext2D | OffscreenCanvasRenderingContext2D;

/** Draws a tile on an empty canvas of `TILE_SIZE * scale` pixels. */
export function drawTile(ctx: Context, drawing: TileDrawing, scale: number): void {
  ctx.setTransform(scale, 0, 0, scale, 0, 0);
  ctx.globalAlpha = drawing.opacity;

  if (drawing.kind === "squares") {
    const side = TILE_SIZE / drawing.perSide;
    ctx.fillStyle = drawing.color;
    ctx.beginPath();
    for (let i = 0; i < drawing.runs.length; i += 3) {
      ctx.rect(drawing.runs[i]! * side, drawing.runs[i + 1]! * side, drawing.runs[i + 2]! * side, side);
    }
    ctx.fill();
    return;
  }

  const { z, x, y } = drawing.coords;
  ctx.lineWidth = drawing.width;
  ctx.lineCap = "round";
  ctx.lineJoin = "round";
  for (const { key, lines } of drawing.groups) {
    // One stroke per colour, so lines of the same colour don't darken each other where they cross.
    ctx.strokeStyle = drawing.colors[key] ?? "#000000";
    ctx.beginPath();
    for (const line of lines) {
      decodePolyline(line).forEach(([lat, lng], i) => {
        const [tx, ty] = toTile(lat, lng, z);
        const px = (tx - x) * TILE_SIZE;
        const py = (ty - y) * TILE_SIZE;
        if (i === 0) {
          ctx.moveTo(px, py);
          // A hair's breadth, so a route that never leaves the pixel still makes a dot.
          ctx.lineTo(px + 0.01, py);
        } else {
          ctx.lineTo(px, py);
        }
      });
    }
    ctx.stroke();
  }
}
