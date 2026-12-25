<script setup lang="ts">
import { computed } from "vue";

const { minutes, progress, time, label } = defineProps<{
  /** Length of the whole phase; the dial has one mark for each of its minutes. */
  minutes: number;
  /** Share of the phase that is left, from 0 to 1. */
  progress: number;
  time: string;
  label: string;
}>();

const MAX_MARKS = 60;

const marks = computed(() => {
  const count = Math.min(MAX_MARKS, minutes < 10 ? minutes * 5 : minutes);
  const every = minutes < 10 ? 1 : 5;

  return Array.from({ length: count }, (_, index) => ({
    angle: (index / count) * 360,
    major: index % every === 0,
  }));
});
</script>

<template>
  <svg class="focus-dial" viewBox="0 0 200 200" role="img" :aria-label="`${label}, ${time}`">
    <g class="dial-marks" stroke="currentColor" stroke-linecap="round">
      <line
        v-for="mark in marks"
        :key="mark.angle"
        x1="100"
        x2="100"
        y1="3"
        :y2="mark.major ? 12 : 8"
        :stroke-width="mark.major ? 2.4 : 1.4"
        :transform="`rotate(${mark.angle} 100 100)`"
      />
    </g>

    <circle class="dial-track" cx="100" cy="100" fill="none" />
    <circle
      v-if="progress > 0"
      class="dial-wedge"
      cx="100"
      cy="100"
      fill="none"
      pathLength="100"
      :stroke-dasharray="`${progress * 100} 100`"
      transform="rotate(-90 100 100)"
    />
    <line
      class="dial-hand"
      x1="100"
      x2="100"
      y1="17"
      y2="58"
      stroke="currentColor"
      stroke-width="3.5"
      stroke-linecap="round"
      :transform="`rotate(${progress * 360} 100 100)`"
    />

    <text
      class="dial-time"
      :class="{ 'dial-time-long': time.length > 5 }"
      x="100"
      y="101"
      text-anchor="middle"
      dominant-baseline="central"
      fill="currentColor"
    >
      {{ time }}
    </text>
  </svg>
</template>

<style scoped>
.focus-dial {
  display: block;
  aspect-ratio: 1;
}

.dial-marks {
  color: var(--ui-text-muted);
}

.dial-track,
.dial-wedge {
  r: 60px;
  stroke-width: 42px;
}

.dial-track {
  stroke: color-mix(in srgb, var(--focus-color) 20%, var(--ui-bg-elevated));
}

.dial-wedge {
  stroke: var(--focus-color);
}

.dial-time {
  font-size: 27px;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
  letter-spacing: -0.03em;
}

.dial-time-long {
  font-size: 22px;
}

/* A small dial drops the marks and thins the ring, which leaves room for legible digits. */
@container focus-body (max-height: 180px) {
  .dial-marks,
  .dial-hand {
    display: none;
  }

  .dial-track,
  .dial-wedge {
    r: 88px;
    stroke-width: 20px;
  }

  .dial-time {
    font-size: 50px;
  }

  .dial-time-long {
    font-size: 40px;
  }
}
</style>
