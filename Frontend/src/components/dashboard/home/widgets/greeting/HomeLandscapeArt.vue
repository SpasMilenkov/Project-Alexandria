<script setup lang="ts">
import { computed } from "vue";

import type { HomeGreetingScene } from "@/enums/home-widget";

import { LANDSCAPE_HEIGHT } from "@/features/home/widgets/landscape/composition";
import { landscapeLight } from "@/features/home/widgets/landscape/light";
import { paintLandscape } from "@/features/home/widgets/landscape/paint";
import { landscapeScene } from "@/features/home/widgets/landscape/scenes";
import { landscapeSky } from "@/features/home/widgets/landscape/sky";

const {
  scene,
  timestamp,
  aspect,
  ground = 0.12,
} = defineProps<{
  scene: HomeGreetingScene;
  timestamp: number;
  /** Width divided by height of the space the picture fills. */
  aspect: number;
  /** Share of the height, from the bottom, that stays plain so text can sit on it. */
  ground?: number;
}>();

const frame = computed(() => {
  const floor = Math.round(LANDSCAPE_HEIGHT / (1 - ground));

  // Small steps keep the shapes steady while a card is being resized.
  return { floor, half: Math.ceil((floor * aspect) / 2 / 10) * 10 };
});

const shapes = computed(() => landscapeScene(scene, frame.value));

const painting = computed(() => {
  const sky = landscapeSky(timestamp);

  return paintLandscape(shapes.value, frame.value, sky, landscapeLight(sky));
});
</script>

<template>
  <svg
    :viewBox="`${-frame.half} 0 ${frame.half * 2} ${frame.floor}`"
    preserveAspectRatio="xMidYMax slice"
    :style="{ background: painting.sky }"
    class="block h-full w-full"
    aria-hidden="true"
    focusable="false"
  >
    <path
      v-for="(shape, index) in painting.shapes"
      :key="index"
      :d="shape.d"
      :fill="shape.line ? 'none' : shape.fill"
      :stroke="shape.line ? shape.fill : undefined"
      :stroke-width="shape.line"
      :stroke-linecap="shape.line ? 'round' : undefined"
    />
  </svg>
</template>
