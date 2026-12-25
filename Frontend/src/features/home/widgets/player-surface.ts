import { contrastRatio, relativeLuminance } from "@/features/playlists/cover/model";
import { parseHex, toHex } from "@/utils/color";

const LIGHT_INK = "#ffffff";
const DARK_INK = "#111827";
const READABLE = 4.5;

const luminance = (hex: string) => {
  const [red, green, blue] = parseHex(hex) as [number, number, number];

  return relativeLuminance(red, green, blue);
};

/** A flat card color taken from a cover, with the text color that stays readable on it. */
export const playerSurface = (cover: string): { surface: string; ink: string } => {
  let surface = cover;

  // Mid tones can be too dark for black text and too bright for white, so those get darker.
  while (contrastRatio(luminance(surface), luminance(LIGHT_INK)) < READABLE) {
    if (contrastRatio(luminance(surface), luminance(DARK_INK)) >= READABLE)
      return { surface, ink: DARK_INK };

    surface = toHex(parseHex(surface).map((channel) => Math.floor(channel * 0.92)));
  }

  return { surface, ink: LIGHT_INK };
};
