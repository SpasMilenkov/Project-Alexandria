<script setup lang="ts">
import { computed } from "vue";

import type { HomeWidget } from "@/types/home";

import HomeFocusDial from "@/components/dashboard/home/widgets/focus/HomeFocusDial.vue";
import { useHomeFocusTimer } from "@/composables/useHomeFocusTimer";
import { HomeFocusStyle } from "@/enums/home-widget";
import {
  type HomeFocusPhase,
  homeFocusAction,
  homeFocusBlocks,
  homeFocusDuration,
  homeFocusLabel,
} from "@/features/home/widgets/focus";
import { useHomeStore } from "@/stores/home";

const STYLE_CLASSES: Record<HomeFocusStyle, string> = {
  [HomeFocusStyle.Ring]: "focus-ring",
  [HomeFocusStyle.Digital]: "focus-digital",
  [HomeFocusStyle.Cycle]: "focus-timeline",
};

const PHASE_CLASSES: Record<HomeFocusPhase, string> = {
  focus: "phase-focus",
  shortBreak: "phase-short-break",
  longBreak: "phase-long-break",
};

const { widget } = defineProps<{ widget: HomeWidget }>();
const home = useHomeStore();
const { state, remaining, toggle, reset, skipBreak } = useHomeFocusTimer(() => widget);
const time = computed(
  () =>
    `${String(Math.floor(remaining.value / 60)).padStart(2, "0")}:${String(remaining.value % 60).padStart(2, "0")}`,
);

const duration = computed(() => homeFocusDuration(state.value.phase, state.value.plan));
const progress = computed(() => Math.min(1, remaining.value / duration.value));

const action = computed(() => homeFocusAction(state.value));

const label = computed(() => homeFocusLabel(state.value));

const blocks = computed(() => homeFocusBlocks(state.value));

const digital = computed(() => widget.options.focusStyle === HomeFocusStyle.Digital);
</script>

<template>
  <div
    class="focus-widget relative min-h-0 min-w-0 flex-1 text-gray-900 dark:text-gray-100"
    :class="[STYLE_CLASSES[widget.options.focusStyle], PHASE_CLASSES[state.phase]]"
    :data-focus-style="widget.options.focusStyle"
    :data-focus-status="state.status"
    :data-focus-phase="state.phase"
  >
    <!-- The color drains out of the card as the time passes. -->
    <div
      v-if="digital"
      class="focus-level absolute inset-x-0 bottom-0"
      :style="{ height: `${progress * 100}%` }"
      aria-hidden="true"
    />

    <div class="focus-layout absolute inset-0">
      <HomeFocusDial
        v-if="widget.options.focusStyle === HomeFocusStyle.Ring"
        :minutes="duration / 60"
        :progress="progress"
        :time="time"
        :label="label"
      />

      <div class="focus-readout min-w-0">
        <p class="focus-label truncate font-semibold" role="status" :title="label">
          <span
            class="focus-phase-dot mr-1.5 inline-block size-2 rounded-full"
            aria-hidden="true"
          />{{ label }}
        </p>
        <p
          v-if="widget.options.focusStyle !== HomeFocusStyle.Ring"
          class="focus-time font-bold tabular-nums"
          :class="{ 'focus-time-long': time.length > 5 }"
        >
          {{ time }}
        </p>
        <p class="focus-session text-xs text-gray-600 dark:text-gray-400">
          Session {{ state.session }} of {{ state.plan.focusSessions }}
        </p>
      </div>

      <div
        v-if="widget.options.focusStyle === HomeFocusStyle.Cycle"
        class="focus-cycle flex min-h-0 items-end gap-1"
        aria-hidden="true"
      >
        <div
          v-for="block in blocks"
          :key="block.index"
          class="focus-block relative min-w-0 overflow-hidden rounded-md"
          :class="[PHASE_CLASSES[block.phase], { 'focus-block-current': block.current }]"
          :style="{ flex: block.minutes }"
        >
          <span
            class="focus-block-fill absolute inset-y-0 left-0"
            :style="{
              width: `${block.current ? (1 - progress) * 100 : Number(block.done) * 100}%`,
            }"
          />
        </div>
      </div>

      <div class="focus-controls">
        <UButton
          v-if="state.status !== 'idle'"
          class="focus-reset focus-side justify-center rounded-full"
          color="neutral"
          variant="ghost"
          icon="i-lucide-rotate-ccw"
          aria-label="Reset timer"
          title="Reset timer"
          :disabled="home.isEditing"
          @click="reset"
        />
        <UButton
          class="focus-toggle justify-center rounded-full"
          color="primary"
          variant="solid"
          :icon="state.status === 'running' ? 'i-lucide-pause' : 'i-lucide-play'"
          :ui="{ leadingIcon: 'icon-solid' }"
          :aria-label="action"
          :title="action"
          :disabled="home.isEditing"
          @click="toggle"
        />
        <UButton
          v-if="state.phase !== 'focus'"
          class="focus-skip focus-side justify-center rounded-full"
          color="neutral"
          variant="ghost"
          icon="i-lucide-skip-forward"
          :ui="{ leadingIcon: 'icon-solid' }"
          aria-label="Skip break"
          title="Skip break"
          :disabled="home.isEditing"
          @click="skipBreak"
        />
      </div>
    </div>
  </div>
</template>

<style scoped>
.focus-widget {
  container: focus-body / size;
}

/* The main color stands for work. Breaks go gray, so a glance tells the two apart. */
.phase-focus {
  --focus-color: var(--ui-primary);
}

.phase-short-break,
.phase-long-break {
  --focus-color: var(--color-gray-500);
}

.dark .phase-short-break,
.dark .phase-long-break {
  --focus-color: var(--color-gray-400);
}

.focus-layout {
  display: grid;
  grid-template:
    "readout" auto
    "visual" minmax(0, 1fr)
    "controls" auto / minmax(0, 1fr);
  gap: 0.75rem;
  place-items: center;
  text-align: center;
}

.focus-dial {
  grid-area: visual;
  width: min(100cqi, calc(100cqb - 7.5rem));
}

.focus-readout {
  grid-area: readout;
  max-width: 100%;
}

.focus-label {
  font-size: clamp(0.8125rem, min(5cqi, 6cqb), 1.25rem);
  line-height: 1.4;
}

.focus-phase-dot {
  background: var(--focus-color);
}

.focus-session {
  margin-top: 0.125rem;
}

.focus-controls {
  --play: 3rem;
  --side: 2.25rem;
  grid-area: controls;
  display: grid;
  grid-template: "reset play skip" var(--play) / var(--side) var(--play) var(--side);
  gap: 0.5rem;
  place-items: center;
}

.focus-toggle {
  grid-area: play;
  width: var(--play);
  height: var(--play);
}

.focus-side {
  width: var(--side);
  height: var(--side);
}

.focus-reset {
  grid-area: reset;
}

.focus-skip {
  grid-area: skip;
}

.focus-time {
  line-height: 1;
  letter-spacing: -0.04em;
}

/* Digital: the whole card is the timer. A light wash keeps the digits readable on any main color. */
.focus-level {
  background: color-mix(in srgb, var(--focus-color) 32%, transparent);
}

.focus-digital .focus-layout {
  grid-template:
    "readout" minmax(0, 1fr)
    "controls" auto / minmax(0, 1fr);
  padding: 1rem;
}

.focus-digital .focus-time {
  margin-block: 0.06em;
  font-size: clamp(1.5rem, min(30cqi, 38cqb), 12rem);
}

.focus-digital .focus-time-long {
  font-size: clamp(1.25rem, min(24cqi, 38cqb), 10rem);
}

/* Cycle: the plan is the picture. Focus stands tall and breaks sit low. */
.focus-timeline .focus-time {
  font-size: clamp(1.5rem, min(18cqi, 24cqb), 5rem);
}

.focus-cycle {
  grid-area: visual;
  width: 100%;
  height: min(100%, max(9rem, 24cqi));
}

.focus-block {
  height: 100%;
  background: color-mix(in srgb, var(--focus-color) 26%, var(--ui-bg-elevated));
}

.focus-block.phase-short-break {
  height: 45%;
}

.focus-block.phase-long-break {
  height: 70%;
}

.focus-block-fill {
  background: var(--focus-color);
}

.focus-block-current {
  outline: 2px solid var(--focus-color);
  outline-offset: 2px;
}

.focus-timeline .focus-cycle {
  padding: 4px;
}

@container focus-body (min-aspect-ratio: 5 / 4) and (min-height: 181px) {
  .focus-ring .focus-layout,
  .focus-timeline .focus-layout {
    gap: 1rem 2rem;
  }

  .focus-ring .focus-layout {
    grid-template:
      "visual readout" minmax(0, 1fr)
      "visual controls" minmax(0, 1fr) / auto minmax(0, max-content);
    justify-content: center;
  }

  .focus-ring .focus-dial {
    width: min(52cqi, 100cqb);
  }

  .focus-ring .focus-readout {
    align-self: end;
  }

  .focus-ring .focus-controls {
    align-self: start;
  }

  .focus-ring .focus-label {
    font-size: clamp(1rem, min(5cqi, 12cqb), 2rem);
  }

  .focus-timeline .focus-layout {
    grid-template:
      "readout controls" auto
      "visual visual" minmax(0, 1fr) / minmax(0, 1fr) auto;
  }

  .focus-timeline .focus-readout {
    justify-self: start;
    text-align: left;
  }

  .focus-timeline .focus-time {
    font-size: clamp(1.75rem, min(14cqi, 28cqb), 5rem);
  }
}

@container focus-body (max-height: 180px) {
  .focus-layout,
  .focus-digital .focus-layout {
    gap: 0.5rem;
  }

  .focus-controls {
    --play: 2.5rem;
    --side: 2rem;
  }

  .focus-ring .focus-layout,
  .focus-digital .focus-layout {
    grid-template: "visual readout controls" minmax(0, 1fr) / auto minmax(0, 1fr) auto;
  }

  .focus-ring .focus-layout {
    column-gap: 1rem;
  }

  .focus-digital .focus-layout {
    grid-template: "readout controls" minmax(0, 1fr) / minmax(0, 1fr) auto;
    padding: 0.75rem;
  }

  .focus-ring .focus-dial {
    width: min(100cqb, 55cqi);
  }

  .focus-ring .focus-readout,
  .focus-digital .focus-readout,
  .focus-timeline .focus-readout {
    justify-self: start;
    text-align: left;
  }

  .focus-digital .focus-time {
    font-size: clamp(1.5rem, min(20cqi, 56cqb), 5rem);
  }

  .focus-timeline .focus-layout {
    grid-template:
      "readout controls" auto
      "visual visual" minmax(0, 1fr) / minmax(0, 1fr) auto;
    gap: 0.25rem 0.5rem;
  }

  .focus-timeline .focus-time {
    font-size: clamp(1.25rem, min(17cqi, 38cqb), 3rem);
  }

  .focus-timeline .focus-session {
    display: none;
  }
}

/* The dial and the buttons fill the row, so the phase is left to the colors and screen readers. */
@container focus-body (max-width: 400px) and (max-height: 180px) {
  .focus-ring .focus-layout {
    grid-template: "visual controls" minmax(0, 1fr) / minmax(0, 1fr) auto;
    column-gap: 0.5rem;
  }

  .focus-ring .focus-readout {
    position: absolute;
    width: 1px;
    height: 1px;
    overflow: hidden;
    clip-path: inset(50%);
  }
}

/* The two side buttons move under the play button where the row has no room for them. */
@container focus-body (max-width: 260px) and (max-height: 180px) {
  .focus-controls {
    --side: 1.5rem;
    grid-template:
      "play play" var(--play)
      "reset skip" var(--side) / var(--side) var(--side);
    gap: 0.25rem;
  }

  /* Without a skip button, reset sits centered under play. */
  .focus-controls:not(:has(.focus-skip)) .focus-reset {
    grid-column: 1 / -1;
  }

  .focus-timeline .focus-controls:not(:has(.focus-skip)) .focus-reset {
    grid-column: auto;
  }

  .focus-digital .focus-session,
  .focus-timeline .focus-label {
    display: none;
  }

  .focus-digital .focus-layout {
    padding: 0.5rem;
  }

  .focus-digital .focus-time {
    font-size: clamp(1.125rem, 21cqi, 3rem);
  }

  .focus-digital .focus-time-long {
    font-size: clamp(1rem, 17cqi, 2.5rem);
  }

  .focus-timeline .focus-controls {
    grid-template: "play reset" var(--play) / var(--play) var(--side);
  }

  .focus-timeline[data-focus-phase="focus"][data-focus-status="idle"] .focus-controls {
    grid-template: "play" var(--play) / var(--play);
  }

  .focus-timeline .focus-skip {
    grid-area: reset;
    align-self: end;
  }

  .focus-timeline .focus-reset {
    align-self: start;
  }

  .focus-timeline:not([data-focus-phase="focus"]) .focus-side {
    --side: 1.25rem;
  }

  .focus-timeline .focus-time {
    font-size: clamp(1.125rem, 18cqi, 2.5rem);
  }
}
</style>
