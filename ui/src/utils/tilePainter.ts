import { TILE_SIZE, drawTile } from "./heatmapDrawing";
import type { TileDrawing } from "./heatmapDrawing";
import type { DrawReply, DrawRequest } from "../workers/heatmapTile.worker";

/** Paints tiles onto canvases on the page, with the drawing itself done by a worker. */
export interface TilePainter {
  paint: (canvas: HTMLCanvasElement, drawing: TileDrawing) => Promise<void>;
  close: () => void;
}

export function createTilePainter(): TilePainter {
  const scale = Math.max(1, Math.ceil(window.devicePixelRatio));
  const size = (canvas: HTMLCanvasElement) => {
    canvas.width = TILE_SIZE * scale;
    canvas.height = TILE_SIZE * scale;
  };

  // Browsers from before 2023 can't draw in a worker: slower there, but the same map.
  if (typeof OffscreenCanvas === "undefined") {
    return {
      paint: async (canvas, drawing) => {
        size(canvas);
        drawTile(canvas.getContext("2d")!, drawing, scale);
      },
      close: () => {},
    };
  }

  const worker = new Worker(new URL("../workers/heatmapTile.worker.ts", import.meta.url), { type: "module" });
  const waiting = new Map<number, { resolve: (bitmap: ImageBitmap) => void; reject: (error: Error) => void }>();
  let lastId = 0;

  worker.onmessage = ({ data }: MessageEvent<DrawReply>) => {
    const caller = waiting.get(data.id);
    waiting.delete(data.id);
    if ("bitmap" in data) caller?.resolve(data.bitmap);
    else caller?.reject(new Error(data.error));
  };
  worker.onerror = (event) => {
    const error = new Error(event.message || "The map couldn't be drawn.");
    waiting.forEach((caller) => caller.reject(error));
    waiting.clear();
  };

  return {
    paint: async (canvas, drawing) => {
      const bitmap = await new Promise<ImageBitmap>((resolve, reject) => {
        const id = ++lastId;
        waiting.set(id, { resolve, reject });
        worker.postMessage({ id, drawing, scale } satisfies DrawRequest);
      });
      size(canvas);
      canvas.getContext("bitmaprenderer")!.transferFromImageBitmap(bitmap);
    },
    close: () => worker.terminate(),
  };
}
