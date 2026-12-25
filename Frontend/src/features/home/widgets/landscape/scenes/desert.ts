import {
  type LandscapeFrame,
  type LandscapeScene,
  slots,
} from "@/features/home/widgets/landscape/composition";
import {
  type LandscapeShape,
  type Point,
  below,
  circle,
  polygon,
  roughness,
  sampleLine,
  valueAt,
} from "@/features/home/widgets/landscape/shapes";

const PLAIN = 214;
const ROCK = "#c06a45";
const SHADE = "#4a2b38";

const at = (x: number, y: number) => `${x.toFixed(1)} ${y.toFixed(1)}`;

interface Butte {
  x: number;
  base: number;
  width: number;
  height: number;
  haze: number;
  seed: number;
}

const butte = ({ x, base, width, height, haze, seed }: Butte): LandscapeShape[] => {
  const top = base - height;
  const half = width / 2;
  const scree = height * 0.42;
  const wall = base - scree;
  const split = x + width * 0.12;
  const left: Point[] = [
    [x - half, top + 3],
    [x - half * 1.03, top + (wall - top) * 0.4],
    [x - half * 1.09, top + (wall - top) * 0.44],
    [x - half * 1.12, wall],
  ];
  const right: Point[] = [
    [x + half, top],
    [x + half * 1.02, top + (wall - top) * 0.52],
    [x + half * 1.09, top + (wall - top) * 0.56],
    [x + half * 1.12, wall],
  ];
  const columns = Math.max(2, Math.round(width / 11));
  const cracks = Array.from({ length: columns }, (_, index): LandscapeShape => {
    const cx = x - half + ((index + 0.3 + valueAt(index, seed) * 0.5) * width) / columns;
    const thickness = 1.6 + valueAt(index, seed + 1) * 2.6;
    const drop = (wall - top) * (0.55 + valueAt(index, seed + 2) * 0.45);

    return {
      d: polygon([
        [cx, top + 3],
        [cx + thickness, top + 4],
        [cx + thickness * 0.8, top + drop],
        [cx + thickness * 0.2, top + drop + 3],
      ]),
      color: ROCK,
      haze: Math.min(1, haze + 0.02),
      faces: cx < split ? "right" : "away",
    };
  });

  return [
    {
      d: polygon([
        [x - half * 0.7, top + 1],
        ...left,
        [x - half * 1.12 - scree * 1.35, base],
        [split, base],
        [split - 2, wall],
        [split, top],
      ]),
      color: ROCK,
      haze,
      faces: "left",
    },
    {
      d: polygon([
        [split, top],
        ...right,
        [x + half * 1.12 + scree * 1.35, base],
        [split, base],
        [split - 2, wall],
      ]),
      color: ROCK,
      haze,
      faces: "right",
    },
    ...cracks,
  ];
};

interface Dune {
  x: number;
  crest: number;
  left: number;
  right: number;
  base: number;
  haze: number;
  color: string;
}

/** One dune: a lit windward back, and a slip face that falls away from the crest. */
const dune = ({ x, crest, left, right, base, haze, color }: Dune): LandscapeShape[] => {
  const tall = base - crest;
  const outline = `M${at(x - left, base)}C${at(x - left * 0.62, base - tall * 0.12)} ${at(x - left * 0.36, crest + tall * 0.2)} ${at(x, crest)}`;
  const lee = `C${at(x + right * 0.24, crest + tall * 0.34)} ${at(x + right * 0.56, base - tall * 0.2)} ${at(x + right, base)}`;
  const foot = `C${at(x + right * 0.52, base + 2)} ${at(x + right * 0.12, base + 1)} ${at(x - left * 0.12, base)}`;
  const edge = `C${at(x + right * 0.2, base - tall * 0.34)} ${at(x - left * 0.1, crest + tall * 0.42)} ${at(x, crest)}Z`;

  return [
    { d: `${outline}${lee}Z`, color, haze, faces: "left" },
    { d: `M${at(x, crest)}${lee}${foot}${edge}`, color, haze, faces: "right" },
  ];
};

const saguaro = (x: number, base: number, height: number): string => {
  const arm = height * 0.2;

  return [
    `M${at(x, base + 6)}V${(base - height).toFixed(1)}`,
    `M${at(x, base - height * 0.36)}H${(x - arm * 0.45).toFixed(1)}Q${at(x - arm, base - height * 0.36)} ${at(x - arm, base - height * 0.5)}V${(base - height * 0.76).toFixed(1)}`,
    `M${at(x, base - height * 0.48)}H${(x + arm * 0.45).toFixed(1)}Q${at(x + arm, base - height * 0.48)} ${at(x + arm, base - height * 0.62)}V${(base - height * 0.88).toFixed(1)}`,
  ].join("");
};

const mesas = (frame: LandscapeFrame): LandscapeShape[] => {
  const edge = frame.half + 40;
  const spacing = 330;
  // The middle belongs to the two buttes placed by hand below.
  const scattered = slots(frame, spacing)
    .filter((slot) => slot !== 0)
    .flatMap((slot) =>
      butte({
        x: (slot + (valueAt(slot, 71) - 0.5) * 0.4) * spacing,
        base: PLAIN + 4,
        width: 34 + valueAt(slot, 72) * 60,
        height: 58 + valueAt(slot, 73) * 34,
        haze: 0.4,
        seed: 800 + slot,
      }),
    );

  return [
    {
      d: below(
        sampleLine(-edge, edge, 6, (x) => {
          const table = roughness(x / 120, 9, 2);
          const step = Math.round(table * 7) / 7;

          return PLAIN - 8 - (step * 0.75 + table * 0.25) * 48;
        }),
        PLAIN + 4,
      ),
      color: "#a9778a",
      haze: 0.7,
    },
    ...scattered,
    ...butte({ x: -92, base: PLAIN + 4, width: 32, height: 78, haze: 0.34, seed: 51 }),
    ...butte({ x: 62, base: PLAIN + 5, width: 84, height: 104, haze: 0.22, seed: 52 }),
    {
      d: below(
        sampleLine(-edge, edge, 10, (x) => PLAIN - roughness(x / 160, 18, 2) * 9),
        frame.floor,
      ),
      color: "#d99a63",
      haze: 0.24,
    },
  ];
};

const DUNE_ROWS = [
  { base: 244, spacing: 230, tall: 22, haze: 0.15, color: "#e6ab70", seed: 91 },
  { base: 270, spacing: 290, tall: 31, haze: 0.08, color: "#e2a064", seed: 93 },
  { base: 300, spacing: 370, tall: 42, haze: 0.03, color: "#dd9558", seed: 95 },
];

const dunes = (frame: LandscapeFrame): LandscapeShape[] => {
  const edge = frame.half + 40;

  return DUNE_ROWS.flatMap(({ base, spacing, tall, haze, color, seed }) => {
    const sweep = (x: number) => base - 3 - roughness(x / spacing, seed + 8, 2) * 10;

    return [
      { d: below(sampleLine(-edge, edge, 10, sweep), frame.floor), color, haze },
      ...slots(frame, spacing).flatMap((slot) =>
        dune({
          x: (slot + 0.15 + (valueAt(slot, seed) - 0.5) * 0.5) * spacing,
          crest: base - tall * (0.65 + valueAt(slot, seed + 1) * 0.6),
          left: spacing * (0.62 + valueAt(slot, seed + 2) * 0.25),
          right: spacing * (0.42 + valueAt(slot, seed + 3) * 0.2),
          base: base + 2,
          haze,
          color,
        }),
      ),
    ];
  });
};

const nearGround = (frame: LandscapeFrame): LandscapeShape[] => {
  const edge = frame.half + 40;
  const ground = (x: number) => 300 - roughness((x + 30) / 150, 58, 3) * 16;
  const cacti = [
    [-Math.min(frame.half - 34, 210), 92],
    [-Math.min(frame.half - 34, 210) + 34, 40],
    [Math.min(frame.half - 24, 250), 62],
  ] as const;
  const shrubs = slots(frame, 46)
    .filter((slot) => valueAt(slot, 120) > 0.45)
    .map((slot) => {
      const x = (slot + valueAt(slot, 121)) * 46;
      const size = 3 + valueAt(slot, 122) * 5;

      return circle(x, ground(x) + 1, size) + circle(x + size, ground(x) + 2, size * 0.7);
    });

  return [
    { d: below(sampleLine(-edge, edge, 8, ground), frame.floor), color: SHADE, haze: 0 },
    ...cacti.map(([x, height]) => ({
      d: saguaro(x, ground(x), height),
      color: SHADE,
      haze: 0,
      line: height * 0.1,
    })),
    { d: shrubs.join(""), color: SHADE, haze: 0 },
  ];
};

export const desert = (frame: LandscapeFrame): LandscapeScene => ({
  horizon: PLAIN,
  clouds: 1690,
  back: mesas(frame),
  front: [...dunes(frame), ...nearGround(frame)],
});
