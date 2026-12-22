/** A handful of evenly spaced, round tick values spanning `[min, max]` (D3's "nice ticks" idea). */
export function niceTicks(min: number, max: number, count = 3): number[] {
  if (min === max) return [min];

  const rawStep = (max - min) / count;
  const magnitude = 10 ** Math.floor(Math.log10(rawStep));
  const residual = rawStep / magnitude;
  const step = (residual > 5 ? 10 : residual > 2 ? 5 : residual > 1 ? 2 : 1) * magnitude;

  const ticks: number[] = [];
  for (let v = Math.ceil(min / step) * step; v <= max + step * 1e-6; v += step) {
    ticks.push(Math.round(v / step) * step);
  }
  return ticks.length > 0 ? ticks : [min, max];
}

/** About how wide an axis label's character is, px, and the space to keep between two labels. */
const CHAR_W = 6;
const LABEL_GAP = 6;

/**
 * Show every nth axis label so that they don't run into each other: `every` where there's room (as on a
 * computer), a multiple of it where there isn't. `spacing` is the distance between two neighbours, px.
 */
export function labelStep(labels: readonly string[], spacing: number, every = 1): number {
  if (spacing <= 0) return every;
  const needed = Math.max(0, ...labels.map((l) => l.length)) * CHAR_W + LABEL_GAP;
  return every * Math.max(1, Math.ceil(needed / (spacing * every)));
}
