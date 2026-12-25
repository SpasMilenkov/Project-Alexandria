import {
  type LandscapeFrame,
  type LandscapeScene,
  plain,
  slots,
  wave,
} from "@/features/home/widgets/landscape/composition";
import {
  type LandscapeShape,
  type Point,
  polygon,
  softFir,
  valueAt,
} from "@/features/home/widgets/landscape/shapes";

const NEAR = "#17382f";

/** A fire lookout on stilts, the one built thing in the forest. */
const lookout = (x: number, base: number, haze: number): LandscapeShape[] => {
  const deck = base - 44;
  const timber = "#6d4a3a";
  const beam = (from: Point, to: Point, line: number): LandscapeShape => ({
    d: `M${from.join(" ")}L${to.join(" ")}`,
    color: timber,
    haze,
    line,
  });
  const wall = (from: number, to: number, faces: "left" | "right"): LandscapeShape => ({
    d: polygon([
      [x + from, deck],
      [x + from, deck - 14],
      [x + to, deck - 14],
      [x + to, deck],
    ]),
    color: "#a5694a",
    haze,
    faces,
  });
  const pane = (from: number, to: number): LandscapeShape => ({
    d: polygon([
      [x + from, deck - 4.5],
      [x + from, deck - 11],
      [x + to, deck - 11],
      [x + to, deck - 4.5],
    ]),
    color: "#c7d6da",
    haze: haze * 0.6,
    glows: true,
  });

  return [
    beam([x - 9, deck], [x - 13, base + 8], 1.8),
    beam([x + 9, deck], [x + 13, base + 8], 1.8),
    beam([x - 9.5, deck + 3], [x + 11.5, deck + 23], 1),
    beam([x + 9.5, deck + 3], [x - 11.5, deck + 23], 1),
    beam([x - 11, deck + 23], [x + 12.8, deck + 44], 1),
    beam([x + 11, deck + 23], [x - 12.8, deck + 44], 1),
    beam([x - 11.4, deck + 23], [x + 11.4, deck + 23], 1.2),
    wall(-10, 2, "left"),
    wall(2, 10, "right"),
    pane(-8, -3.8),
    pane(-2.6, 1),
    pane(3.8, 8.2),
    {
      d: polygon([
        [x - 14.5, deck + 2.2],
        [x - 14.5, deck],
        [x + 14.5, deck],
        [x + 14.5, deck + 2.2],
      ]),
      color: timber,
      haze,
    },
    {
      d: polygon([
        [x - 14, deck - 13.5],
        [x + 2, deck - 24],
        [x + 2, deck - 13.5],
      ]),
      color: "#8d3f35",
      haze,
      faces: "left",
    },
    {
      d: polygon([
        [x + 2, deck - 13.5],
        [x + 2, deck - 24],
        [x + 14, deck - 13.5],
      ]),
      color: "#8d3f35",
      haze,
      faces: "right",
    },
  ];
};

/** A row of firs standing on smooth ground, as one silhouette. */
const firRow = (
  frame: LandscapeFrame,
  ground: (x: number) => number,
  { spacing, height, seed }: { spacing: number; height: number; seed: number },
): string => {
  const firs = slots(frame, spacing).map((slot) => {
    const x = (slot + (valueAt(slot, seed) - 0.5) * 0.5) * spacing;
    const tall = height * (0.68 + valueAt(slot, seed + 1) * 0.42);

    return softFir(x, ground(x) + tall * 0.14, tall);
  });

  return plain(frame, ground) + firs.join("");
};

const ROWS = [
  { y: 196, swell: 9, length: 88, spacing: 19, height: 27, haze: 0.52, color: "#4f8a80", seed: 21 },
  {
    y: 230,
    swell: 8,
    length: 104,
    spacing: 27,
    height: 44,
    haze: 0.32,
    color: "#43806c",
    seed: 22,
  },
  { y: 268, swell: 6, length: 96, spacing: 40, height: 66, haze: 0.15, color: "#336b56", seed: 23 },
];

const mistyRows = (frame: LandscapeFrame): LandscapeShape[] => {
  const tower = Math.min(96, frame.half * 0.42);
  // The knoll that carries the lookout.
  const knoll = (x: number) => 26 * Math.exp(-(((x - tower) / 78) ** 2));

  return ROWS.flatMap((row, index) => {
    const ground = (x: number) =>
      row.y - wave(x, row.length, index * 170) * row.swell - (index === 1 ? knoll(x) : 0);

    return [
      ...(index === 1 ? lookout(tower, ground(tower) - 18, 0.2) : []),
      { d: firRow(frame, ground, row), color: row.color, haze: row.haze },
      // Mist pools at the foot of each row, so the next row stands clear of it.
      {
        d: plain(frame, (x) => ground(x) + row.height * 0.12),
        color: row.color,
        haze: row.haze + 0.2,
      },
    ];
  });
};

const nearTrees = (frame: LandscapeFrame): LandscapeShape[] => {
  const ground = (x: number) => 296 + wave(x, 134, 30) * 5;
  const framing = [
    [-Math.min(frame.half - 30, 218), 158],
    [-Math.min(frame.half - 30, 218) + 58, 88],
    [Math.min(frame.half - 20, 254), 112],
  ] as const;

  return [
    { d: plain(frame, ground), color: NEAR, haze: 0 },
    {
      d: framing.map(([x, tall]) => softFir(x, ground(x) + tall * 0.01, tall)).join(""),
      color: NEAR,
      haze: 0,
    },
  ];
};

export const forest = (frame: LandscapeFrame): LandscapeScene => ({
  horizon: 176,
  clouds: 1660,
  back: [
    {
      d: plain(frame, (x) => 136 - wave(x, 70, 30) * 16 - wave(x, 31, 0) * 4),
      color: "#7d97b8",
      haze: 0.8,
    },
    {
      d: plain(frame, (x) => 164 - wave(x, 82, -120) * 13),
      color: "#6b98a0",
      haze: 0.66,
    },
    ...mistyRows(frame),
  ],
  front: nearTrees(frame),
});
