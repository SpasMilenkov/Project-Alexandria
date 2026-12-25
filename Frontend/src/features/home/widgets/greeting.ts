import type { HomeGreetingOptions } from "@/types/home";

import {
  HomeGreetingColorMode,
  HomeGreetingDecoration,
  HomeGreetingScene,
  HomeGreetingStyle,
} from "@/enums/home-widget";
import { homeClockGreeting, homeClockNumbers } from "@/features/home/widgets/clock/clock";

export const HOME_GREETING_STYLES = [
  {
    value: HomeGreetingStyle.Minimal,
    label: "Minimal",
    description: "A quiet greeting with a small decoration beside it.",
  },
  {
    value: HomeGreetingStyle.Welcome,
    label: "Welcome",
    description: "A generous headline and room for a little personality.",
  },
  {
    value: HomeGreetingStyle.Landscape,
    label: "Landscape",
    description: "A poster that follows the sun and the moon through your day.",
  },
];

export const HOME_GREETING_SCENES = [
  {
    value: HomeGreetingScene.Mountains,
    label: "Mountains",
    description: "A cabin on a still lake below the snow line.",
  },
  {
    value: HomeGreetingScene.Valley,
    label: "Valley",
    description: "A river winding out between green hills.",
  },
  {
    value: HomeGreetingScene.Forest,
    label: "Forest",
    description: "A fire lookout above the misty treetops.",
  },
  {
    value: HomeGreetingScene.Desert,
    label: "Desert",
    description: "Dunes and red rock under a wide sky.",
  },
];

export const HOME_GREETING_DECORATIONS = [
  { value: HomeGreetingDecoration.None, label: "None" },
  { value: HomeGreetingDecoration.SunPixel, label: "Pixel sun" },
  { value: HomeGreetingDecoration.MoonPixel, label: "Pixel moon" },
  { value: HomeGreetingDecoration.CoffeePixel, label: "Pixel coffee" },
  { value: HomeGreetingDecoration.PlantPixel, label: "Pixel plant" },
  { value: HomeGreetingDecoration.CatPixel, label: "Pixel cat" },
  { value: HomeGreetingDecoration.DogPixel, label: "Pixel dog" },
  { value: HomeGreetingDecoration.DuckPixel, label: "Pixel duck" },
  { value: HomeGreetingDecoration.VinylPixel, label: "Pixel vinyl" },
  { value: HomeGreetingDecoration.WaveEmoji, label: "👋 Waving hand" },
  { value: HomeGreetingDecoration.CoffeeEmoji, label: "☕ Coffee" },
  { value: HomeGreetingDecoration.BooksEmoji, label: "📚 Books" },
  { value: HomeGreetingDecoration.SunEmoji, label: "☀️ Sun" },
  { value: HomeGreetingDecoration.MoonEmoji, label: "🌙 Moon" },
  { value: HomeGreetingDecoration.PlantEmoji, label: "🪴 Plant" },
  { value: HomeGreetingDecoration.CatEmoji, label: "🐈 Cat" },
  { value: HomeGreetingDecoration.DogEmoji, label: "🐕 Dog" },
  { value: HomeGreetingDecoration.DuckEmoji, label: "🦆 Duck" },
  { value: HomeGreetingDecoration.VinylEmoji, label: "💿 Record" },
];

export const HOME_GREETING_COLOR_MODES = [
  { value: HomeGreetingColorMode.Monochrome, label: "Monochrome" },
  { value: HomeGreetingColorMode.Colored, label: "Colored" },
];

export const isHomeGreetingPixelArt = (decoration: HomeGreetingDecoration) =>
  decoration >= HomeGreetingDecoration.SunPixel && decoration <= HomeGreetingDecoration.VinylPixel;

export const HOME_GREETING_EMOJIS: Partial<Record<HomeGreetingDecoration, string>> = {
  [HomeGreetingDecoration.WaveEmoji]: "👋",
  [HomeGreetingDecoration.CoffeeEmoji]: "☕",
  [HomeGreetingDecoration.BooksEmoji]: "📚",
  [HomeGreetingDecoration.SunEmoji]: "☀️",
  [HomeGreetingDecoration.MoonEmoji]: "🌙",
  [HomeGreetingDecoration.PlantEmoji]: "🪴",
  [HomeGreetingDecoration.CatEmoji]: "🐈",
  [HomeGreetingDecoration.DogEmoji]: "🐕",
  [HomeGreetingDecoration.DuckEmoji]: "🦆",
  [HomeGreetingDecoration.VinylEmoji]: "💿",
};

/** The greeting in two parts, so the name can carry more weight than the words around it. */
export const homeGreetingParts = (
  timestamp: number,
  options: HomeGreetingOptions,
  accountName: string | null | undefined,
) => {
  const custom = options.greetingHeading?.trim();
  const { hour24 } = homeClockNumbers(timestamp, undefined);
  const late = !custom && hour24 < 5;
  const lead = custom || (late ? "Still up" : homeClockGreeting(hour24));
  const name = options.greetingShowName ? (accountName?.trim() ?? "") : "";

  return { lead, name, ending: late ? "?" : "" };
};

export const homeGreetingHeading = (
  timestamp: number,
  options: HomeGreetingOptions,
  accountName: string | null | undefined,
) => {
  const { lead, name, ending } = homeGreetingParts(timestamp, options, accountName);

  return `${name ? `${lead}, ${name}` : lead}${ending}`;
};
