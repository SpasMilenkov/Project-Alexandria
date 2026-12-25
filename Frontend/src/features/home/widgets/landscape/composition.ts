import { type LandscapeShape, outline, sampleLine } from "@/features/home/widgets/landscape/shapes";

/** Every scene is composed in a sky and land area this tall; only the width changes. */
export const LANDSCAPE_HEIGHT = 300;

export interface LandscapeFrame {
  /** x runs from -half to half, so the subject stays centered at any width. */
  half: number;
  /** Bottom of the picture. The part below LANDSCAPE_HEIGHT carries the greeting. */
  floor: number;
}

export interface LandscapeScene {
  /** Where the sun and moon touch the ground. */
  horizon: number;
  /** Seed for the clouds, so each scene has its own. */
  clouds: number;
  /** Top of the sky-colored water, when there is any. */
  water?: { top: number; bottom: number };
  back: LandscapeShape[];
  front: LandscapeShape[];
}

const range = (from: number, to: number) =>
  Array.from({ length: Math.max(0, to - from + 1) }, (_, index) => from + index);

export const slots = ({ half }: LandscapeFrame, spacing: number) =>
  range(Math.floor(-half / spacing) - 1, Math.ceil(half / spacing) + 1);

interface Rise {
  x: number;
  crest: number;
  /** How far the long, gentle side and the short, steep side reach from the crest. */
  long: number;
  short: number;
  base: number;
  haze: number;
  color: string;
  /** Turns the hill around, so the long side lies on the right. */
  flip?: boolean;
}

/** A hill as one long sweep, with a single flat shadow falling away from its crest. */
export const rise = ({
  x,
  crest,
  long,
  short,
  base,
  haze,
  color,
  flip = false,
}: Rise): LandscapeShape[] => {
  const tall = base - crest;
  const side = flip ? -1 : 1;
  const at = (dx: number, y: number) => `${(x + dx * side).toFixed(1)} ${y.toFixed(1)}`;
  const back = `M${at(-long, base)}C${at(-long * 0.6, base - tall * 0.16)} ${at(-long * 0.32, crest + tall * 0.06)} ${at(0, crest)}`;
  const steep = `C${at(short * 0.3, crest + tall * 0.02)} ${at(short * 0.5, base - tall * 0.14)} ${at(short, base)}`;
  const edge = `H${(x - long * 0.1 * side).toFixed(1)}C${at(short * 0.26, base - tall * 0.3)} ${at(-long * 0.13, crest + tall * 0.46)} ${at(0, crest)}Z`;

  return [
    { d: `${back}${steep}Z`, color, haze, faces: flip ? "right" : "left" },
    { d: `M${at(0, crest)}${steep}${edge}`, color, haze, faces: flip ? "left" : "right" },
  ];
};

/** Smooth ground: a line that is only ever gently curved, filled down to `floor`. */
export const plain = (
  frame: LandscapeFrame,
  height: (x: number) => number,
  floor = frame.floor,
) => {
  const line = sampleLine(-frame.half - 60, frame.half + 60, 30, height);

  return outline(line, [
    [line.at(-1)![0], floor],
    [line[0]![0], floor],
  ]);
};

export const wave = (x: number, length: number, shift: number) => Math.sin((x + shift) / length);
