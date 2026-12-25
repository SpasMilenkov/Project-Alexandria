import type { LandscapeSky } from "@/features/home/widgets/landscape/sky";

import { parseHex, toHex } from "@/utils/color";
import { clamp } from "@/utils/math";

export type Rgb = [number, number, number];

interface LightKey {
  /** Flat sky tones, from the far edge of the sky to the ring next to the sun or moon. */
  sky: [string, string, string, string];
  ambient: string;
  direct: string;
  haze: string;
  disc: string;
  cloud: string;
  /** How strongly stars and lit windows show. */
  dark: number;
}

const NIGHT: LightKey = {
  sky: ["#0d1736", "#121f45", "#182954", "#203564"],
  ambient: "#33457a",
  direct: "#5a72a8",
  haze: "#22376a",
  disc: "#f4eedb",
  cloud: "#1d2f5c",
  dark: 1,
};

const DAWN: LightKey = {
  sky: ["#34437f", "#5d5b97", "#946f9f", "#d6939a"],
  ambient: "#585d94",
  direct: "#a9809c",
  haze: "#8d729f",
  disc: "#ffe9d2",
  cloud: "#b583a0",
  dark: 0.55,
};

const SUNRISE: LightKey = {
  sky: ["#7fa3c4", "#b9bcc4", "#f0c7a4", "#fbb783"],
  ambient: "#7d83a6",
  direct: "#ffc79b",
  haze: "#e8b79c",
  disc: "#fff3d6",
  cloud: "#fbdcc0",
  dark: 0,
};

const MORNING: LightKey = {
  sky: ["#7dbbd6", "#97cadc", "#b6d9df", "#d9e8dc"],
  ambient: "#a3aad0",
  direct: "#fff0d2",
  haze: "#b5d3da",
  disc: "#fffbea",
  cloud: "#f3f6ee",
  dark: 0,
};

const DAY: LightKey = {
  sky: ["#5aa9d6", "#74b8de", "#91c8e5", "#b4daeb"],
  ambient: "#a9b3da",
  direct: "#fffaee",
  haze: "#a5cde0",
  disc: "#fffdf0",
  cloud: "#f4f9fa",
  dark: 0,
};

const GOLDEN: LightKey = {
  sky: ["#7ba7c6", "#b9bfc6", "#eccbaa", "#fdd294"],
  ambient: "#a08fb0",
  direct: "#ffd696",
  haze: "#dfbda4",
  disc: "#fff6d2",
  cloud: "#fbe3b8",
  dark: 0,
};

const SUNSET: LightKey = {
  sky: ["#4d4c8a", "#925b91", "#dc6f70", "#fb9a5f"],
  ambient: "#7a6494",
  direct: "#ff9f70",
  haze: "#c76e7e",
  disc: "#ffe49a",
  cloud: "#f08a72",
  dark: 0.1,
};

const DUSK: LightKey = {
  sky: ["#262e66", "#40407f", "#6b4f8c", "#a86687"],
  ambient: "#454c86",
  direct: "#8a6d9a",
  haze: "#5a4d86",
  disc: "#fbeed8",
  cloud: "#7d5789",
  dark: 0.6,
};

export interface LandscapeLight {
  sky: [string, string, string, string];
  ambient: Rgb;
  direct: Rgb;
  haze: Rgb;
  disc: string;
  cloud: string;
  dark: number;
  /** Which side the light comes from: -1 left, 1 right. */
  direction: -1 | 1;
}

const toLinear = (channel: number) => {
  const value = channel / 255;

  return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
};

const toChannel = (linear: number) => {
  const value = clamp(linear, 0, 1);
  const encoded = value <= 0.0031308 ? value * 12.92 : 1.055 * value ** (1 / 2.4) - 0.055;

  return Math.round(encoded * 255);
};

export const linearRgb = (hex: string): Rgb => parseHex(hex).map(toLinear) as Rgb;

export const linearHex = (color: Rgb) => toHex(color.map(toChannel));

export const mixRgb = (from: Rgb, to: Rgb, amount: number): Rgb =>
  from.map((channel, index) => channel + (to[index]! - channel) * amount) as Rgb;

// Oklab keeps the blend between two sky tones clean, where RGB passes through gray.
const toOklab = ([r, g, b]: Rgb): Rgb => {
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
  const m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
  const s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);

  return [
    0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
    1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
    0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s,
  ];
};

const fromOklab = ([lightness, a, b]: Rgb): Rgb => {
  const l = (lightness + 0.3963377774 * a + 0.2158037573 * b) ** 3;
  const m = (lightness - 0.1055613458 * a - 0.0638541728 * b) ** 3;
  const s = (lightness - 0.0894841775 * a - 1.291485548 * b) ** 3;

  return [
    4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
    -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
    -0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s,
  ];
};

export const mixHex = (from: string, to: string, amount: number) => {
  if (amount <= 0) return from;
  if (amount >= 1) return to;

  return linearHex(fromOklab(mixRgb(toOklab(linearRgb(from)), toOklab(linearRgb(to)), amount)));
};

const timeline = ({ sunrise, sunset }: LandscapeSky): [number, LightKey][] => {
  const noon = (sunrise + sunset) / 2;
  const morning = Math.min(sunrise + 2, noon - 0.5);
  const golden = Math.max(sunset - 1.3, noon + 0.5);

  return [
    [sunrise - 1.5, NIGHT],
    [sunrise - 0.5, DAWN],
    [sunrise + 0.3, SUNRISE],
    [morning, MORNING],
    [noon - 0.25, DAY],
    [Math.max(golden - 1.5, noon), DAY],
    [golden, GOLDEN],
    [sunset - 0.1, SUNSET],
    [sunset + 0.6, DUSK],
    [sunset + 1.6, NIGHT],
  ];
};

export const landscapeLight = (sky: LandscapeSky): LandscapeLight => {
  const keys = timeline(sky);
  const next = keys.findIndex(([hour]) => hour > sky.hour);
  const [fromHour, from] = keys[next <= 0 ? keys.length - 1 : next - 1]!;
  const [toHour, to] = next <= 0 ? [fromHour, NIGHT] : keys[next]!;
  const amount = toHour > fromHour ? clamp((sky.hour - fromHour) / (toHour - fromHour), 0, 1) : 0;
  const blend = (a: string, b: string) => mixHex(a, b, amount);

  return {
    sky: from.sky.map((tone, index) => blend(tone, to.sky[index]!)) as LandscapeLight["sky"],
    ambient: linearRgb(blend(from.ambient, to.ambient)),
    direct: linearRgb(blend(from.direct, to.direct)),
    haze: linearRgb(blend(from.haze, to.haze)),
    disc: blend(from.disc, to.disc),
    cloud: blend(from.cloud, to.cloud),
    dark: from.dark + (to.dark - from.dark) * amount,
    direction: (sky.sun ?? sky.moon ?? 0.5) < 0.5 ? -1 : 1,
  };
};

export const luminanceOf = ([r, g, b]: Rgb) => 0.2126 * r + 0.7152 * g + 0.0722 * b;
