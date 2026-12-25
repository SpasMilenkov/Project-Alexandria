/** Reads a `#rrggbb` (or `rrggbb`) color into its three 0-255 channels. */
export const parseHex = (hex: string): number[] => {
  const value = hex.replace("#", "");

  return [0, 2, 4].map((offset) => parseInt(value.slice(offset, offset + 2), 16));
};

/** Formats 0-255 channels as a lowercase `#rrggbb` string. */
export const toHex = (channels: number[]): string =>
  `#${channels.map((channel) => channel.toString(16).padStart(2, "0")).join("")}`;

/**
 * Most common coarse color of RGBA pixel data: channels snap to steps of 32 and mostly
 * transparent pixels are skipped. Ties go to the color seen first. Null when nothing is visible.
 * With `exact` it is the average of the pixels behind that color instead of the step itself.
 */
export const dominantColorOf = (
  data: Uint8ClampedArray,
  { exact = false }: { exact?: boolean } = {},
): string | null => {
  const groups = new Map<string, { count: number; step: number[]; sum: number[] }>();

  for (let index = 0; index < data.length; index += 4) {
    if (data[index + 3]! >= 128) {
      const pixel = [data[index]!, data[index + 1]!, data[index + 2]!];
      const step = pixel.map((channel) => Math.min(255, Math.round(channel / 32) * 32));
      const key = step.join(",");
      const group = groups.get(key) ?? { count: 0, step, sum: [0, 0, 0] };

      group.count += 1;
      group.sum = group.sum.map((total, channel) => total + pixel[channel]!);
      groups.set(key, group);
    }
  }

  let dominant: { count: number; step: number[]; sum: number[] } | null = null;

  for (const group of groups.values()) {
    if (group.count > (dominant?.count ?? 0)) dominant = group;
  }

  if (!dominant) return null;

  const { count, step, sum } = dominant;

  return toHex(exact ? sum.map((total) => Math.round(total / count)) : step);
};
