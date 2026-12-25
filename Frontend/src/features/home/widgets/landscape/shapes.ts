import { mulberry32 } from "@/utils/random";

export type Point = [number, number];

export interface LandscapeShape {
  d: string;
  /** The material's own color in neutral light. */
  color: string;
  /** 0 is right in front of you, 1 has faded into the air. */
  haze: number;
  /** Which way the surface faces. Without it the surface is lit evenly. */
  faces?: "left" | "right" | "away";
  /** Draws the path as a line of this width instead of filling it. */
  line?: number;
  /** Shines by itself once it gets dark, like a window. */
  glows?: boolean;
  /** Takes the sky's tone instead of the light on the land: 0 is the zenith, 1 next to the sun. */
  sky?: number;
}

const round = (value: number) => Math.round(value * 10) / 10;

export const polygon = (points: Point[]) =>
  `M${points.map(([x, y]) => `${round(x)} ${round(y)}`).join("L")}Z`;

/** A smooth line through the points, without the opening move. */
const through = (points: Point[]) => {
  let d = "";

  for (let index = 1; index < points.length; index++) {
    const from = points[index - 1]!;
    const to = points[index]!;
    const [ax, ay] = points[index - 2] ?? from;
    const [bx, by] = points[index + 1] ?? to;

    d += `C${round(from[0] + (to[0] - ax) / 6)} ${round(from[1] + (to[1] - ay) / 6)} ${round(to[0] - (bx - from[0]) / 6)} ${round(to[1] - (by - from[1]) / 6)} ${round(to[0])} ${round(to[1])}`;
  }

  return d;
};

/** An area with smooth sides. Only where one side ends and the next begins can there be a corner. */
export const outline = (...sides: Point[][]) => {
  const [first, ...rest] = sides as [Point[], ...Point[][]];
  const start = `M${round(first[0]![0])} ${round(first[0]![1])}${through(first)}`;

  return `${start}${rest.map((side) => `L${round(side[0]![0])} ${round(side[0]![1])}${through(side)}`).join("")}Z`;
};

/** Straight sides with every corner rounded off, for anything built or cut out. */
export const softPolygon = (points: Point[], radius: number) => {
  const toward = ([ax, ay]: Point, [bx, by]: Point): string => {
    const length = Math.hypot(bx - ax, by - ay) || 1;
    const share = Math.min(0.5, radius / length);

    return `${round(ax + (bx - ax) * share)} ${round(ay + (by - ay) * share)}`;
  };

  return `${points
    .map((point, index) => {
      const before = points.at(index - 1)!;
      const after = points[(index + 1) % points.length]!;

      return `${index ? "L" : "M"}${toward(point, before)}Q${round(point[0])} ${round(point[1])} ${toward(point, after)}`;
    })
    .join("")}Z`;
};

/** A plump fir: three soft skirts on a short trunk. */
export const softFir = (x: number, base: number, height: number) => {
  const skirts = [
    { low: 0.1, top: 0.62, reach: 0.36 },
    { low: 0.34, top: 0.83, reach: 0.29 },
    { low: 0.58, top: 1, reach: 0.21 },
  ];
  const trunk: Point[] = [
    [x - height * 0.035, base - height * 0.2],
    [x + height * 0.035, base - height * 0.2],
    [x + height * 0.035, base + height * 0.03],
    [x - height * 0.035, base + height * 0.03],
  ];

  return (
    polygon(trunk) +
    skirts
      .map(({ low, top, reach }) =>
        softPolygon(
          [
            [x, base - height * top],
            [x + height * reach, base - height * low],
            [x - height * reach, base - height * low],
          ],
          height * 0.12,
        ),
      )
      .join("")
  );
};

/** A flat-bottomed cloud made of a few round puffs. */
export const softCloud = (x: number, y: number, width: number, lean: number) => {
  const base = width * 0.13;
  const pill = `M${round(x - width / 2 + base)} ${round(y)}h${round(width - base * 2)}a${round(base)} ${round(base)} 0 0 0 0 ${round(-base * 2)}h${round(base * 2 - width)}a${round(base)} ${round(base)} 0 0 0 0 ${round(base * 2)}Z`;

  // The arcs run the same way round as the pill, so overlaps stay filled.
  return (
    pill +
    circle(x - width * 0.14 * lean, y - width * 0.22, width * 0.18) +
    circle(x + width * 0.13 * lean, y - width * 0.18, width * 0.13)
  );
};

/** A closed area below a line, down to `floor`. */
export const below = (line: Point[], floor: number) =>
  polygon([...line, [line.at(-1)![0], floor], [line[0]![0], floor]]);

export const circle = (x: number, y: number, size: number) => {
  const radius = round(size);
  const across = round(radius * 2);

  return `M${round(x - radius)} ${round(y)}a${radius} ${radius} 0 1 0 ${across} 0a${radius} ${radius} 0 1 0 ${-across} 0Z`;
};

// One random value per whole number, so widening the picture adds to it without moving anything.
export const valueAt = (index: number, seed: number) =>
  mulberry32(Math.imul(index, 374761393) ^ Math.imul(seed, 668265263))();

const noise = (x: number, seed: number) => {
  const index = Math.floor(x);
  const t = x - index;
  const eased = t * t * (3 - 2 * t);
  const from = valueAt(index, seed);

  return from + (valueAt(index + 1, seed) - from) * eased;
};

/** Layered noise in [0, 1]. */
export const roughness = (x: number, seed: number, octaves = 4) => {
  let sum = 0;
  let total = 0;

  for (let octave = 0; octave < octaves; octave++) {
    const weight = 0.5 ** octave;
    sum += noise(x * 2 ** octave, seed + octave * 17) * weight;
    total += weight;
  }

  return sum / total;
};

export const sampleLine = (
  from: number,
  to: number,
  step: number,
  height: (x: number) => number,
): Point[] => {
  const points: Point[] = [];
  const first = Math.floor(from / step);
  const last = Math.ceil(to / step);

  for (let index = first; index <= last; index++) points.push([index * step, height(index * step)]);

  return points;
};
