<script setup lang="ts">
import { computed, ref } from "vue";

import { useSeekScrub } from "@/composables/useSeekScrub";
import { formatPlaybackTime } from "@/utils/date-formatters";

const { currentTime, duration, bufferedEnd } = defineProps<{
  currentTime: number;
  duration: number;
  bufferedEnd: number;
}>();

const emit = defineEmits<{
  seek: [seconds: number];
}>();

const hoverFraction = ref<number | null>(null);

const { shownSeconds, onRangeInput, onRangeChange } = useSeekScrub({
  currentTime: () => currentTime,
  seek: (seconds) => emit("seek", seconds),
});

const toPercent = (seconds: number) => {
  if (!duration || duration <= 0) return 0;
  return Math.min(100, Math.max(0, (seconds / duration) * 100));
};

const playedPercent = computed(() => toPercent(shownSeconds.value));
const bufferedPercent = computed(() => toPercent(bufferedEnd));

const showTip = computed(() => hoverFraction.value !== null && duration > 0);
const tipPercent = computed(() => (hoverFraction.value ?? 0) * 100);
const tipLabel = computed(() => formatPlaybackTime((hoverFraction.value ?? 0) * duration));

const valueText = computed(
  () => `${formatPlaybackTime(shownSeconds.value)} of ${formatPlaybackTime(duration)}`,
);

const onPointerMove = (event: PointerEvent) => {
  if (event.pointerType === "touch") return;

  const rect = (event.currentTarget as HTMLElement).getBoundingClientRect();
  if (rect.width <= 0) return;

  hoverFraction.value = Math.min(1, Math.max(0, (event.clientX - rect.left) / rect.width));
};

const onPointerLeave = () => {
  hoverFraction.value = null;
};
</script>

<template>
  <div class="vsb" @pointermove="onPointerMove" @pointerleave="onPointerLeave">
    <div class="vsb-track">
      <span class="vsb-buffered" :style="{ width: `${bufferedPercent}%` }" />
      <span class="vsb-played" :style="{ width: `${playedPercent}%` }" />
    </div>

    <span class="vsb-thumb" :style="{ left: `${playedPercent}%` }" aria-hidden="true" />

    <span
      v-if="showTip"
      class="vsb-tip"
      :style="{ left: `clamp(1.5rem, ${tipPercent}%, calc(100% - 1.5rem))` }"
      aria-hidden="true"
    >
      {{ tipLabel }}
    </span>

    <input
      type="range"
      class="vsb-input"
      min="0"
      :max="duration || 0"
      step="1"
      :value="shownSeconds"
      aria-label="Seek"
      :aria-valuetext="valueText"
      @input="onRangeInput"
      @change="onRangeChange"
    />
  </div>
</template>

<style scoped>
.vsb {
  position: relative;
  display: flex;
  align-items: center;
  height: 1.375rem;
  margin: 0 0.375rem;
  cursor: pointer;
}

.vsb-track {
  position: relative;
  width: 100%;
  height: 4px;
  border-radius: 2px;
  overflow: hidden;
  background: rgba(255, 255, 255, 0.22);
  transition: height 120ms ease-out;
}

.vsb:hover .vsb-track,
.vsb:focus-within .vsb-track {
  height: 6px;
}

.vsb-buffered,
.vsb-played {
  position: absolute;
  left: 0;
  top: 0;
  bottom: 0;
}

.vsb-buffered {
  background: rgba(255, 255, 255, 0.38);
}

.vsb-played {
  background: var(--ui-primary);
}

.vsb-thumb {
  position: absolute;
  top: 50%;
  width: 14px;
  height: 14px;
  border-radius: 50%;
  background: #fff;
  box-shadow: 0 1px 4px rgba(0, 0, 0, 0.45);
  transform: translate(-50%, -50%);
  opacity: 0;
  transition: opacity 120ms ease-out;
  pointer-events: none;
}

.vsb:hover .vsb-thumb,
.vsb:focus-within .vsb-thumb {
  opacity: 1;
}

@media (hover: none) {
  .vsb-thumb {
    opacity: 1;
  }
}

.vsb-tip {
  position: absolute;
  bottom: 1.625rem;
  transform: translateX(-50%);
  padding: 0.25rem 0.5rem;
  border-radius: 0.375rem;
  border: 1px solid rgba(255, 255, 255, 0.1);
  background: #18181b;
  color: #fff;
  font-size: 0.75rem;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  pointer-events: none;
}

.vsb-input {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
  margin: 0;
  opacity: 0;
  cursor: pointer;
}

.vsb:has(.vsb-input:focus-visible) {
  outline: 2px solid var(--ui-primary);
  outline-offset: 2px;
  border-radius: 4px;
}
</style>
