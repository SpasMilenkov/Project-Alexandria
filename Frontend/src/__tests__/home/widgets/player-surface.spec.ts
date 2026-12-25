import { describe, expect, it } from "vitest";

import { playerSurface } from "@/features/home/widgets/player-surface";
import { contrastRatio, relativeLuminance } from "@/features/playlists/cover/model";
import { parseHex } from "@/utils/color";

const luminance = (hex: string) => {
  const [red, green, blue] = parseHex(hex) as [number, number, number];

  return relativeLuminance(red, green, blue);
};

describe("Player card color", () => {
  it.each(["#000000", "#ffffff", "#808080", "#e08020", "#20a0c0", "#ff0000", "#a0a000", "#6080a0"])(
    "keeps the text readable on a %s cover",
    (cover) => {
      const { surface, ink } = playerSurface(cover);

      expect(contrastRatio(luminance(surface), luminance(ink))).toBeGreaterThanOrEqual(4.5);
    },
  );

  it("uses the cover color itself when text already reads well on it", () => {
    expect(playerSurface("#204060")).toEqual({ surface: "#204060", ink: "#ffffff" });
    expect(playerSurface("#ffffff")).toEqual({ surface: "#ffffff", ink: "#111827" });
  });
});
