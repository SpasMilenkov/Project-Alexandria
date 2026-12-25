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
  circle,
  outline,
  valueAt,
} from "@/features/home/widgets/landscape/shapes";

const FLOOR = 212;
const NEAR = "#17402f";

/** The middle of the river and half its width, from the far end of the valley to the viewer. */
const RIVER = [
  [22, 211.5, 1.5],
  [36, 215, 3.5],
  [46, 220.5, 6.5],
  [38, 228, 10],
  [-4, 237, 15],
  [-40, 248, 22],
  [-36, 262, 32],
  [14, 279, 46],
  [58, 300, 62],
  [66, 322, 72],
] as const;

const riverBanks = (wider: number, lift: number): string => {
  const bank = (side: -1 | 1) =>
    RIVER.map(([x, y, half]): Point => [x + side * (half + wider * (half / 30)), y - lift]);

  return outline(bank(-1), bank(1).reverse());
};

const hills = (frame: LandscapeFrame): LandscapeShape[] => {
  const spacing = 380;
  // The middle belongs to the slopes placed by hand below.
  const beyond = slots(frame, spacing)
    .filter((slot) => slot !== 0)
    .flatMap((slot) =>
      rise({
        x: slot * spacing + (valueAt(slot, 31) - 0.5) * 60,
        crest: 118 + valueAt(slot, 32) * 34,
        long: 250,
        short: 170,
        base: FLOOR + 8,
        haze: 0.2,
        color: "#7fae62",
        flip: slot > 0,
      }),
    );

  return [
    {
      d: plain(frame, (x) => 168 - wave(x, 62, 95) * 20 - wave(x, 27, 0) * 5, FLOOR + 4),
      color: "#8fa6c9",
      haze: 0.62,
    },
    {
      d: plain(frame, (x) => 190 - wave(x, 84, -60) * 14, FLOOR + 4),
      color: "#86b08f",
      haze: 0.42,
    },
    ...beyond,
    ...rise({
      x: 74,
      crest: 152,
      long: 190,
      short: 88,
      base: FLOOR + 6,
      haze: 0.28,
      color: "#83b36c",
      flip: true,
    }),
    ...rise({
      x: -150,
      crest: 86,
      long: 260,
      short: 172,
      base: FLOOR + 8,
      haze: 0.16,
      color: "#79ab58",
    }),
    ...rise({
      x: 206,
      crest: 116,
      long: 240,
      short: 166,
      base: FLOOR + 14,
      haze: 0.1,
      color: "#8dbb57",
      flip: true,
    }),
  ];
};

const valleyFloor = (frame: LandscapeFrame): LandscapeShape[] => [
  { d: plain(frame, (x) => FLOOR + 1 - wave(x, 110, 20) * 2), color: "#a9cc6a", haze: 0.12 },
  ...rise({
    x: -196,
    crest: 226,
    long: 260,
    short: 170,
    base: 262,
    haze: 0.07,
    color: "#a2c65c",
  }),
  { d: plain(frame, (x) => 256 - wave(x, 150, 120) * 4), color: "#a2c65c", haze: 0.07 },
  ...rise({
    x: 214,
    crest: 232,
    long: 260,
    short: 170,
    base: 274,
    haze: 0.05,
    color: "#9cc154",
    flip: true,
  }),
  { d: plain(frame, (x) => 268 - wave(x, 160, -60) * 4), color: "#9cc154", haze: 0.05 },
  { d: riverBanks(4, 2.2), color: "#5f8a45", haze: 0.05 },
  { d: riverBanks(0, 0), color: "#ffffff", haze: 0, sky: 0.72 },
];

/** A round tree on a bare trunk; the trunk is a line, so it never cuts into the crown. */
const tree = (x: number, base: number, tall: number): LandscapeShape[] => [
  {
    d: `M${x.toFixed(1)} ${(base + 8).toFixed(1)}V${(base - tall * 0.5).toFixed(1)}`,
    color: NEAR,
    haze: 0,
    line: tall * 0.085,
  },
  {
    d:
      circle(x, base - tall * 0.7, tall * 0.3) +
      circle(x - tall * 0.2, base - tall * 0.56, tall * 0.2) +
      circle(x + tall * 0.21, base - tall * 0.6, tall * 0.19),
    color: NEAR,
    haze: 0,
  },
];

const nearGround = (frame: LandscapeFrame): LandscapeShape[] => {
  const ground = (x: number) => 294 + wave(x, 130, 60) * 7;
  const left = -Math.min(frame.half - 38, 214);
  const right = Math.min(frame.half - 26, 246);
  const trees = [
    [left, 122],
    [left + 52, 58],
    [right, 78],
  ] as const;

  return [
    { d: plain(frame, ground), color: NEAR, haze: 0 },
    ...trees.flatMap(([x, tall]) => tree(x, ground(x), tall)),
  ];
};

export const valley = (frame: LandscapeFrame): LandscapeScene => ({
  horizon: FLOOR - 6,
  clouds: 1601,
  back: hills(frame),
  front: [...valleyFloor(frame), ...nearGround(frame)],
});
