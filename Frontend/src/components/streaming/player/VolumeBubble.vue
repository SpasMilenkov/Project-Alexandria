<script setup lang="ts">
import VolumeLevel from "./VolumeLevel.vue";

/** The level in a bubble that points down at the slider handle. The parent gives it its colors. */
const { volume } = defineProps<{ volume: number }>();
</script>

<template>
  <div
    class="volume-bubble relative flex h-9 min-w-14 items-center justify-center rounded-xl px-3 text-xl shadow-xl"
  >
    <VolumeLevel :volume="volume" />
    <span class="volume-bubble-pointer" aria-hidden="true" />
  </div>
</template>

<style scoped>
/* Only the half below the bubble is drawn, or two see-through layers would show as a darker patch. */
.volume-bubble-pointer {
  position: absolute;
  bottom: -5px;
  left: 50%;
  width: 10px;
  height: 10px;
  border: inherit;
  background: inherit;
  clip-path: polygon(100% 0, 100% 100%, 0 100%);
  transform: translateX(-50%) rotate(45deg);
}
</style>
