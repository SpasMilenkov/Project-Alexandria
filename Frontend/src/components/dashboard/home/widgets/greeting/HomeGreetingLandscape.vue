<script setup lang="ts">
import { useElementSize } from "@vueuse/core";
import { computed, ref } from "vue";

import type { HomeGreetingScene } from "@/enums/home-widget";

import HomeLandscapeArt from "@/components/dashboard/home/widgets/greeting/HomeLandscapeArt.vue";
import { clamp } from "@/utils/math";

defineProps<{ scene: HomeGreetingScene; timestamp: number }>();

const card = ref<HTMLElement | null>(null);
const copy = ref<HTMLElement | null>(null);
const { width, height } = useElementSize(card);
const { height: copyHeight } = useElementSize(copy, undefined, { box: "border-box" });

const measured = computed(() => width.value > 0 && height.value > 0);

// The foreground grows with the text, so the words always sit on one calm, dark color.
const ground = computed(() => {
  const share = (copyHeight.value * 0.94) / height.value;

  return clamp(Math.ceil(share * 50) / 50, 0.14, 0.64);
});
</script>

<template>
  <div ref="card" class="landscape relative isolate min-h-0 min-w-0 flex-1 overflow-hidden">
    <div class="absolute inset-0 -z-10">
      <HomeLandscapeArt
        v-if="measured"
        :scene="scene"
        :timestamp="timestamp"
        :aspect="width / height"
        :ground="ground"
      />
    </div>

    <div class="greeting-scroll absolute inset-x-0 bottom-0 max-h-full overflow-y-auto">
      <div ref="copy" class="landscape-copy text-white dark:text-white">
        <slot />
      </div>
    </div>
  </div>
</template>

<style scoped>
.landscape {
  background: #17382f;
}

.landscape-copy {
  padding: clamp(0.5rem, 3.5cqmin, 1.75rem) clamp(0.75rem, 4.5cqmin, 2rem)
    clamp(0.625rem, 4cqmin, 1.75rem);
}
</style>
