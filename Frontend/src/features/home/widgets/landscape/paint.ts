import type { LandscapeFrame, LandscapeScene } from "@/features/home/widgets/landscape/composition";
import type { LandscapeSky } from "@/features/home/widgets/landscape/sky";

import {
  type LandscapeLight,
  type Rgb,
  linearHex,
  linearRgb,
  luminanceOf,
  mixHex,
  mixRgb,
} from "@/features/home/widgets/landscape/light";
import {
  type LandscapeShape,
  circle,
  softCloud,
  valueAt,
} from "@/features/home/widgets/landscape/shapes";

export interface PaintedShape {
  d: string;
  fill: string;
  line?: number;
}

export interface PaintedLandscape {
  sky: string;
  shapes: PaintedShape[];
  ground: string;
}

interface Spot {
  x: number;
  y: number;
}

const LAMP = "#ffd27a";
const SUN_RADIUS = 21;
const MOON_RADIUS = 15;
const CLOUD_SPACING = 175;
const STAR_SPACING = 26;
// White text sits on the ground, so its luminance stays low enough for a 7:1 ratio.
const GROUND_LUMINANCE = 0.095;

const exposureOf = (faces: LandscapeShape["faces"], direction: number) => {
  if (faces === "away") return 0.02;
  if (faces === "left") return 0.5 - 0.27 * direction;
  if (faces === "right") return 0.5 + 0.27 * direction;

  return 0.54;
};

/** The sky's color at a point between two of its four tones, counted from the zenith. */
const skyTone = (light: LandscapeLight, position: number) => {
  const index = Math.min(2, Math.floor(position));

  return mixHex(light.sky[index]!, light.sky[index + 1]!, position - index);
};

const paintShape = (shape: LandscapeShape, light: LandscapeLight): string => {
  if (shape.sky !== undefined) return skyTone(light, shape.sky * 3);

  const local = linearRgb(shape.color);
  const exposure = exposureOf(shape.faces, light.direction);
  const lit = local.map(
    (channel, index) =>
      channel * (light.ambient[index]! * 0.72 + light.direct[index]! * exposure * 0.95),
  ) as Rgb;
  // Warm colors turn blue in moonlight instead of gray.
  const moonlit = light.ambient.map((channel) => channel * luminanceOf(lit) * 5.2) as Rgb;
  // Green under purple light turns gray, so at dawn and dusk the air colors the land more.
  const isGreen = local[1] > local[0] && local[1] > local[2];
  const twilight = shape.haze && isGreen ? 4 * light.dark * (1 - light.dark) * 0.34 : 0;
  const haze = shape.haze + (1 - shape.haze) * twilight;
  let color = mixRgb(mixRgb(lit, moonlit, light.dark * 0.5), light.haze, haze);

  if (shape.haze === 0 && !shape.glows) {
    const luminance = luminanceOf(color);

    if (luminance > GROUND_LUMINANCE)
      color = color.map((channel) => (channel * GROUND_LUMINANCE) / luminance) as Rgb;
  }

  const painted = linearHex(color);

  return shape.glows ? mixHex(painted, LAMP, Math.min(1, light.dark * 1.5)) : painted;
};

/** The lit part of the moon, as the outline of a circle and the shadow's edge. */
const moonShape = ({ x, y }: Spot, radius: number, phase: number) => {
  const waxing = phase < 0.5;
  const bulge = Math.cos(phase * 2 * Math.PI) * radius;
  const outer = waxing ? 1 : 0;
  const inner = bulge > 0 === waxing ? 0 : 1;

  return `M${x} ${y - radius}A${radius} ${radius} 0 0 ${outer} ${x} ${y + radius}A${Math.abs(bulge).toFixed(2)} ${radius} 0 0 ${inner} ${x} ${y - radius}Z`;
};

const starField = (half: number, moon: Spot | null, size: number, chance: number) => {
  const count = Math.ceil(half / STAR_SPACING);
  let d = "";

  for (let column = -count; column <= count; column++) {
    for (let row = 0; row < 7; row++) {
      const key = column * 31 + row;
      const x = (column + valueAt(key, 501)) * STAR_SPACING;
      const y = (row + valueAt(key, 502)) * 25 + 4;
      const clear = !moon || Math.hypot(x - moon.x, y - moon.y) > 30;

      if (valueAt(key, 503 + size) > chance && clear) d += circle(x, y, size);
    }
  }

  return d;
};

const paintStars = (half: number, moon: Spot | null, light: LandscapeLight): PaintedShape[] => {
  if (light.dark <= 0.3) return [];

  return [
    { size: 0.75, chance: 0.42, fade: 0.45 },
    { size: 1.25, chance: 0.86, fade: 0.9 },
  ]
    .map(({ size, chance, fade }) => ({
      d: starField(half, moon, size, chance),
      fill: mixHex(light.sky[0], light.disc, fade * Math.min(1, light.dark)),
    }))
    .filter(({ d }) => d);
};

const paintClouds = (half: number, seed: number, light: LandscapeLight): PaintedShape[] => {
  let d = "";

  for (
    let slot = Math.floor(-half / CLOUD_SPACING);
    slot <= Math.ceil(half / CLOUD_SPACING);
    slot++
  ) {
    const x = (slot + 0.15 + valueAt(slot, seed) * 0.7) * CLOUD_SPACING;
    const y = 48 + valueAt(slot, seed + 1) * 74;
    const width = 46 + valueAt(slot, seed + 2) * 64;

    if (valueAt(slot, seed + 3) > 0.25)
      d += softCloud(x, y, width, valueAt(slot, seed + 4) > 0.5 ? 1 : -1);
  }

  return d ? [{ d, fill: light.cloud }] : [];
};

const paintWater = (
  { top, bottom }: { top: number; bottom: number },
  half: number,
  light: LandscapeLight,
): PaintedShape[] =>
  [
    { from: top, tone: 1.9 },
    { from: top + 13, tone: 1.35 },
    { from: top + 34, tone: 0.85 },
  ].map(({ from, tone }) => ({
    d: `M${-half - 40} ${from}H${half + 40}V${bottom + 20}H${-half - 40}Z`,
    fill: mixHex(skyTone(light, tone), linearHex(light.ambient), 0.28),
  }));

/** The path of light that the sun or moon leaves on the water. */
const paintGlitter = (top: number, center: number, light: LandscapeLight): PaintedShape => {
  let d = "";

  for (let row = 0; row < 4; row++) {
    const x = center + (valueAt(row, 702) - 0.5) * (8 + row * 3);
    const width = 16 + row * 3.4 + valueAt(row, 701) * 26;

    d += `M${Math.round(x - width / 2)} ${Math.round(top + 7 + row * 9)}h${Math.round(width)}`;
  }

  return { d, fill: mixHex(light.sky[3], light.disc, 0.55), line: 3 };
};

const paintMoon = (moon: Spot, phase: number, light: LandscapeLight): PaintedShape[] => [
  { d: circle(moon.x, moon.y, MOON_RADIUS), fill: mixHex(light.sky[3], light.disc, 0.1) },
  { d: moonShape(moon, MOON_RADIUS, phase), fill: light.disc },
];

export const paintLandscape = (
  scene: LandscapeScene,
  { half }: LandscapeFrame,
  sky: LandscapeSky,
  light: LandscapeLight,
): PaintedLandscape => {
  const reach = Math.min(half * 0.8, 520);
  const place = (progress: number): Spot => ({
    x: Math.round((progress * 2 - 1) * reach),
    y: Math.round(scene.horizon - 6 - Math.sin(progress * Math.PI) * (scene.horizon - 50)),
  });
  const sun = sky.sun === null ? null : place(sky.sun);
  const moonlit = (1 - Math.cos(sky.moonPhase * 2 * Math.PI)) / 2;
  // Around the new moon there is nothing to see, only stars.
  const moon = sky.moon === null || moonlit < 0.03 ? null : place(sky.moon);
  // Around sunrise and sunset the glow stays with the sun, even while it is below the ground.
  // Without either, what is left of the light lies along the horizon.
  const { x, y } = sun ?? moon ?? { x: 0, y: scene.horizon + 50 };
  const shapes: PaintedShape[] = [230, 138, 72].map((ring, index) => ({
    d: circle(x, y, ring),
    fill: light.sky[index + 1]!,
  }));

  shapes.push(...paintStars(half, moon, light));

  if (sun) shapes.push({ d: circle(sun.x, sun.y, SUN_RADIUS), fill: light.disc });
  if (moon) shapes.push(...paintMoon(moon, sky.moonPhase, light));

  shapes.push(...paintClouds(half, scene.clouds, light));

  if (scene.water) {
    shapes.push(...paintWater(scene.water, half, light));

    if (sun ?? moon) shapes.push(paintGlitter(scene.water.top, x, light));
  }

  for (const shape of [...scene.back, ...scene.front])
    shapes.push({ d: shape.d, fill: paintShape(shape, light), line: shape.line });

  return { sky: light.sky[0], shapes, ground: shapes.at(-1)!.fill };
};
