import { describe, expect, it } from "vitest";

import { HOME_GREETING_SCENES } from "@/features/home/widgets/greeting";
import { LANDSCAPE_HEIGHT } from "@/features/home/widgets/landscape/composition";
import { landscapeLight } from "@/features/home/widgets/landscape/light";
import { paintLandscape } from "@/features/home/widgets/landscape/paint";
import { landscapeScene } from "@/features/home/widgets/landscape/scenes";
import { landscapeSky } from "@/features/home/widgets/landscape/sky";
import { contrastRatio, relativeLuminance } from "@/features/playlists/cover/model";
import { parseHex } from "@/utils/color";

const frame = { half: 260, floor: LANDSCAPE_HEIGHT / 0.7 };

const luminance = (hex: string) => {
  const [red, green, blue] = parseHex(hex) as [number, number, number];

  return relativeLuminance(red, green, blue);
};

describe("Greeting landscapes", () => {
  it.each(HOME_GREETING_SCENES)(
    "draws $label at every hour with ground that keeps the greeting readable",
    ({ value }) => {
      const scene = landscapeScene(value, frame);

      for (let hour = 0; hour < 24; hour++) {
        const sky = landscapeSky(new Date(2026, 5, 21, hour).getTime());
        const painting = paintLandscape(scene, frame, sky, landscapeLight(sky));

        expect(painting.shapes.map(({ d }) => d).join("")).not.toMatch(/NaN|undefined|Infinity/u);
        // The subtitle and date use gray-200, the dimmest text on the picture.
        expect(
          contrastRatio(luminance("#e5e7eb"), luminance(painting.ground)),
          `hour ${hour}`,
        ).toBeGreaterThan(4.5);
      }
    },
  );

  it("shows the sun by day and the moon by night", () => {
    const noon = landscapeSky(new Date(2026, 5, 21, 13).getTime());
    const midnight = landscapeSky(new Date(2026, 5, 21, 1).getTime());

    expect(noon.sun).not.toBeNull();
    expect(noon.moon).toBeNull();
    expect(midnight.sun).toBeNull();
    expect(midnight.moon).not.toBeNull();
  });
});
