/** Limits `value` to [min, max]; an inverted range collapses to `min`. */
export const clamp = (value: number, min: number, max: number) =>
  Math.max(min, Math.min(max, value));

/** How much of `total` that `value` covers, from 0 to 100. An unknown total or value gives 0. */
export const percentOf = (value: number, total: number) => {
  if (!Number.isFinite(value) || !Number.isFinite(total) || total <= 0) return 0;

  return clamp((value / total) * 100, 0, 100);
};
