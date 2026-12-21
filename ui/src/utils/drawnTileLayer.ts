import * as L from "leaflet";
import { TILE_SIZE } from "./heatmapDrawing";
import type { TileDrawing } from "./heatmapDrawing";
import type { TilePainter } from "./tilePainter";
import { getErrorMessage } from "./errors";
import type { TileCoords } from "../types/heatmap";

/** Tiles remembered per layer: a good few screens' worth, at several zooms. */
const MAX_CACHED = 250;
/** How long the previous layer stays under a new one that is fading in, ms. */
const FADE_MS = 250;

/** The map once: with only `noWrap`, Leaflet still asks for tiles beside it. A hair smaller, so rounding can't let those in. */
const WORLD: L.LatLngBoundsLiteral = [
  [-85, -179.999],
  [85, 179.999],
];

/** Data by tile, the least recently used dropped first. */
export class TileCache<T> {
  private readonly tiles = new Map<string, T>();

  constructor(private readonly load: (coords: TileCoords, signal: AbortSignal) => Promise<T>) {}

  async get(coords: TileCoords, signal: AbortSignal): Promise<T> {
    const key = `${coords.z}/${coords.x}/${coords.y}`;
    const known = this.tiles.get(key);
    const tile = known ?? (await this.load(coords, signal));
    this.tiles.delete(key);
    this.tiles.set(key, tile);
    if (this.tiles.size > MAX_CACHED) this.tiles.delete(this.tiles.keys().next().value!);
    return tile;
  }
}

export interface DrawnTileLayerOptions<T> {
  pane: string;
  cache: TileCache<T>;
  painter: TilePainter;
  drawing: (tile: T, coords: TileCoords) => TileDrawing;
  /** Called with what went wrong when tiles fail to load, and with null once they all have. */
  onError: (message: string | null) => void;
}

/**
 * A map layer drawn from tiles of data: fetches the ones in view (and then those around it, ready for
 * the next pan), drops the requests for tiles that have left the view, and can retry failed ones.
 */
export class DrawnTileLayer<T> extends L.GridLayer {
  /** Everything in view has arrived at least once. */
  complete = false;
  private readonly requests = new Map<HTMLElement, AbortController>();
  private readonly failed = new Map<HTMLElement, () => void>();
  private around = new AbortController();

  constructor(private readonly source: DrawnTileLayerOptions<T>) {
    super({
      pane: source.pane,
      tileSize: TILE_SIZE,
      minNativeZoom: 1,
      noWrap: true,
      bounds: WORLD,
      updateWhenZooming: false,
    });
    this.on("load", () => {
      this.complete = true;
      this.loadAround();
    });
    this.on("tileunload", ({ tile }: L.TileEvent) => {
      this.requests.get(tile)?.abort();
      this.requests.delete(tile);
      if (this.failed.delete(tile) && this.failed.size === 0) source.onError(null);
    });
  }

  override onRemove(map: L.Map): this {
    super.onRemove(map);
    this.around.abort();
    this.requests.forEach((request) => request.abort());
    this.requests.clear();
    if (this.failed.size > 0) this.source.onError(null);
    this.failed.clear();
    return this;
  }

  retryFailed(): void {
    const again = [...this.failed.values()];
    this.failed.clear();
    this.source.onError(null);
    again.forEach((retry) => retry());
  }

  protected override createTile(coords: L.Coords, done: L.DoneCallback): HTMLElement {
    const canvas = document.createElement("canvas");
    const attempt = async () => {
      const request = new AbortController();
      this.requests.set(canvas, request);
      try {
        // Leaflet's zoom is for 256-pixel tiles; ours are twice that, so one zoom further out.
        const at = { z: coords.z - 1, x: coords.x, y: coords.y };
        const tile = await this.source.cache.get(at, request.signal);
        if (request.signal.aborted) return;
        await this.source.painter.paint(canvas, this.source.drawing(tile, at));
        done(undefined, canvas);
      } catch (err) {
        if (request.signal.aborted) return;
        this.failed.set(canvas, () => void attempt());
        this.source.onError(getErrorMessage(err));
        done(err instanceof Error ? err : new Error(String(err)), canvas);
      }
    };
    void attempt();
    return canvas;
  }

  /** Fetches the ring of tiles just outside the view. Failing is fine: they're asked for again when they come into view. */
  private loadAround(): void {
    const map = this._map;
    if (!map) return;
    this.around.abort();
    this.around = new AbortController();
    const { signal } = this.around;
    const zoom = map.getZoom();
    const { min, max } = map.getPixelBounds();
    if (!min || !max || !Number.isInteger(zoom) || zoom < 1) return;
    const [x0, y0, x1, y1] = [min.x, min.y, max.x, max.y].map((v) => Math.floor(v / TILE_SIZE)) as [number, number, number, number];
    const across = 2 ** (zoom - 1);
    for (let x = Math.max(0, x0 - 1); x <= Math.min(across - 1, x1 + 1); x++) {
      for (let y = Math.max(0, y0 - 1); y <= Math.min(across - 1, y1 + 1); y++) {
        if (x >= x0 && x <= x1 && y >= y0 && y <= y1) continue;
        this.source.cache.get({ z: zoom - 1, x, y }, signal).catch(() => {});
      }
    }
  }
}

/** Shows one layer at a time in a pane, keeping the old one up until the new one has loaded. */
export class LayerSwitch<T> {
  private layers: DrawnTileLayer<T>[] = [];

  constructor(private readonly map: L.Map) {}

  get current(): DrawnTileLayer<T> | undefined {
    return this.layers.at(-1);
  }

  show(next: DrawnTileLayer<T> | null): void {
    // One that never finished loading is no use as a stand-in.
    this.keep((layer) => next !== null && layer.complete);
    if (!next) return;
    this.layers.push(next);
    next.once("load", () => setTimeout(() => this.keep((layer) => this.layers.indexOf(layer) >= this.layers.indexOf(next)), FADE_MS));
    next.addTo(this.map);
  }

  private keep(wanted: (layer: DrawnTileLayer<T>) => boolean): void {
    const [stay, go] = [this.layers.filter(wanted), this.layers.filter((layer) => !wanted(layer))];
    this.layers = stay;
    go.forEach((layer) => layer.remove());
  }
}
