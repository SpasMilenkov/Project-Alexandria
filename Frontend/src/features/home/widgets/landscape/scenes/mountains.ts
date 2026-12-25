import {
  type LandscapeFrame,
  type LandscapeScene,
  plain,
  rise,
  slots,
  wave,
} from "@/features/home/widgets/landscape/composition";
import {
  type LandscapeShape,
  type Point,
  outline,
  softFir,
  softPolygon,
  valueAt,
} from "@/features/home/widgets/landscape/shapes";

const FOOT = 216;
const LAKE = 236;
const ROCK = "#7783c0";
const SNOW = "#fffaf4";
const NEAR = "#17363f";

interface Peak {
  x: number;
  top: number;
  /** Half of the width at the foot. */
  reach: number;
  haze: number;
  /** Where the snow ends, as a share of the way out from the top. */
  snow: number;
}

/** How far below the top a slope is at a share of the way out: rounded first, then straight. */
const fall = (out: number) => {
  const soft = 0.07;

  return (Math.hypot(out, soft) - soft) / (Math.hypot(1, soft) - soft);
};

const slopeOf = ({ x, top, reach }: Peak, side: -1 | 1, until = 1): Point[] =>
  Array.from({ length: 9 }, (_, index) => {
    const out = (index / 8) ** 1.5 * until;

    return [x + side * reach * out, top + (FOOT - top) * fall(out)];
  });

/** The line where the lit side meets the shaded one, winding down from the top. */
const ridgeOf = ({ x, top, reach }: Peak, until = 1): Point[] =>
  Array.from({ length: 9 }, (_, index) => {
    const down = (index / 8) * until;

    return [x + reach * 0.13 * Math.sin(down * 6.6) * (0.25 + down), top + (FOOT - top) * down];
  });

/** The lower edge of the snow: two soft tongues between the slope and the ridge. */
const thaw = (from: Point, to: Point, depth: number): Point[] =>
  [0, 0.26, 0.5, 0.76, 1].map((share, index): Point => [
    from[0] + (to[0] - from[0]) * share,
    from[1] + (to[1] - from[1]) * share + [0, 1, 0.1, 0.65, 0][index]! * depth,
  ]);

const mountain = (peak: Peak): LandscapeShape[] =>
  ([-1, 1] as const).flatMap((side) => {
    const faces = side < 0 ? "left" : "right";
    const edge = slopeOf(peak, side, peak.snow);
    const ridge = ridgeOf(peak, fall(peak.snow));

    return [
      {
        d: outline(slopeOf(peak, side), [...ridgeOf(peak)].reverse()),
        color: ROCK,
        haze: peak.haze,
        faces,
      },
      {
        d: outline(
          edge,
          thaw(edge.at(-1)!, ridge.at(-1)!, (FOOT - peak.top) * 0.13),
          [...ridge].reverse(),
        ),
        color: SNOW,
        haze: peak.haze * 0.5,
        faces,
      },
    ];
  });

const range = (frame: LandscapeFrame): LandscapeShape[] => {
  const spacing = 400;

  return [
    {
      d: plain(frame, (x) => 178 - wave(x, 58, 40) * 14 - wave(x, 25, 10) * 5, FOOT),
      color: "#8c9cc4",
      haze: 0.66,
    },
    // The middle belongs to the two peaks placed by hand below.
    ...slots(frame, spacing)
      .filter((slot) => slot !== 0)
      .flatMap((slot) =>
        mountain({
          x: (slot + (valueAt(slot, 61) - 0.5) * 0.2) * spacing,
          top: 116 + valueAt(slot, 62) * 26,
          reach: 118 + valueAt(slot, 63) * 30,
          haze: 0.44,
          snow: 0.32,
        }),
      ),
    ...mountain({ x: -78, top: 124, reach: 112, haze: 0.38, snow: 0.32 }),
    ...mountain({ x: 62, top: 64, reach: 168, haze: 0.18, snow: 0.38 }),
  ];
};

const foothills = (frame: LandscapeFrame): LandscapeShape[] => {
  const spacing = 300;

  return [
    { d: plain(frame, (x) => 211 - wave(x, 90, 30) * 3, LAKE), color: "#6fa48c", haze: 0.26 },
    ...slots(frame, spacing).flatMap((slot) =>
      rise({
        x: (slot - 0.42 + (valueAt(slot, 71) - 0.5) * 0.24) * spacing,
        crest: 186 + valueAt(slot, 72) * 12,
        long: 230,
        short: 150,
        base: LAKE - 6,
        haze: 0.2,
        color: "#5f9a82",
        flip: valueAt(slot, 73) > 0.5,
      }),
    ),
    { d: plain(frame, (x) => LAKE - 9 - wave(x, 130, 200) * 3, LAKE), color: "#7fb98a", haze: 0.1 },
  ];
};

const cabin = (x: number, base: number, size: number): LandscapeShape[] => {
  const at = (dx: number, dy: number): Point => [x + dx * size, base - dy * size];
  const box = (left: number, low: number, right: number, high: number) =>
    softPolygon([at(left, low), at(left, high), at(right, high), at(right, low)], size * 0.04);

  return [
    { d: box(0.28, 0.5, 0.46, 1.08), color: "#4a3b4f", haze: 0.04 },
    {
      d: softPolygon(
        [at(-0.62, 0), at(-0.62, 0.5), at(0, 0.96), at(0.62, 0.5), at(0.62, 0)],
        size * 0.05,
      ),
      color: "#a8644a",
      haze: 0.04,
    },
    {
      d: `M${at(-0.8, 0.42).join(" ")}L${at(0, 1.02).join(" ")}L${at(0.8, 0.42).join(" ")}`,
      color: "#4a3b4f",
      haze: 0.04,
      line: size * 0.16,
    },
    { d: box(-0.17, 0.14, 0.17, 0.48), color: "#fff0c4", haze: 0.04, glows: true },
  ];
};

const nearShore = (frame: LandscapeFrame): LandscapeShape[] => {
  const bank = (x: number) => 268 - wave(x, 118, -10) * 9;
  const ground = (x: number) => 296 + wave(x, 140, -40) * 6;
  const home = Math.min(118, frame.half * 0.45);
  const left = -Math.min(frame.half - 26, 222);
  const right = Math.min(frame.half - 14, 262);
  const firs = [
    [left, 132],
    [left + 50, 78],
    [right, 88],
  ] as const;

  return [
    { d: plain(frame, bank), color: "#8fc98a", haze: 0.05 },
    ...cabin(home, bank(home) + 3, 27),
    { d: plain(frame, ground), color: NEAR, haze: 0 },
    {
      d: firs.map(([x, tall]) => softFir(x, ground(x) + tall * 0.01, tall)).join(""),
      color: NEAR,
      haze: 0,
    },
  ];
};

export const mountains = (frame: LandscapeFrame): LandscapeScene => ({
  horizon: FOOT - 4,
  clouds: 1690,
  water: { top: LAKE, bottom: 300 },
  back: [...range(frame), ...foothills(frame)],
  front: nearShore(frame),
});
