import { TILE_SIZE, drawTile } from "../utils/heatmapDrawing";
import type { TileDrawing } from "../utils/heatmapDrawing";

/** Draws heatmap tiles off the page's thread, so the map stays smooth however many lines there are. */

export interface DrawRequest {
  id: number;
  drawing: TileDrawing;
  scale: number;
}

export type DrawReply = { id: number; bitmap: ImageBitmap } | { id: number; error: string };

self.onmessage = ({ data }: MessageEvent<DrawRequest>) => {
  const { id, drawing, scale } = data;
  try {
    const canvas = new OffscreenCanvas(TILE_SIZE * scale, TILE_SIZE * scale);
    drawTile(canvas.getContext("2d")!, drawing, scale);
    const bitmap = canvas.transferToImageBitmap();
    self.postMessage({ id, bitmap } satisfies DrawReply, { transfer: [bitmap] });
  } catch (err) {
    self.postMessage({ id, error: String(err) } satisfies DrawReply);
  }
};
