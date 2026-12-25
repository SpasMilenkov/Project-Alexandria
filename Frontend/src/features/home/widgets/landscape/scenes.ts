import type { LandscapeFrame, LandscapeScene } from "@/features/home/widgets/landscape/composition";

import { HomeGreetingScene } from "@/enums/home-widget";
import { desert } from "@/features/home/widgets/landscape/scenes/desert";
import { forest } from "@/features/home/widgets/landscape/scenes/forest";
import { mountains } from "@/features/home/widgets/landscape/scenes/mountains";
import { valley } from "@/features/home/widgets/landscape/scenes/valley";

const SCENES: Record<HomeGreetingScene, (frame: LandscapeFrame) => LandscapeScene> = {
  [HomeGreetingScene.Mountains]: mountains,
  [HomeGreetingScene.Valley]: valley,
  [HomeGreetingScene.Forest]: forest,
  [HomeGreetingScene.Desert]: desert,
};

export const landscapeScene = (scene: HomeGreetingScene, frame: LandscapeFrame) =>
  SCENES[scene](frame);
