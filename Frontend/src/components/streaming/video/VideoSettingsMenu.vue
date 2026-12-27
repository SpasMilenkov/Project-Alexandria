<script setup lang="ts">
import { storeToRefs } from "pinia";
import { computed } from "vue";

import type { RepeatMode } from "@/stores/player/types";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import {
  SPEED_OPTIONS,
  formatBitrate,
  sizeLabel,
  videoQualityOptions,
} from "@/features/player/quality";
import { usePlayerStore } from "@/stores/stream-player";

const store = usePlayerStore();
const { variantTracks, activeVariantId, abrEnabled, playbackRate, repeatMode, context, orderBusy } =
  storeToRefs(store);

const REPEAT_OPTIONS: { value: RepeatMode; label: string }[] = [
  { value: "off", label: "Off" },
  { value: "all", label: "All" },
  { value: "one", label: "This video" },
];

const qualityOptions = computed(() => videoQualityOptions(variantTracks.value));
const activeTrack = computed(() => variantTracks.value.find((track) => track.active) ?? null);

const autoSublabel = computed(() => {
  const label = activeTrack.value && sizeLabel(activeTrack.value);
  if (!label) return "";
  return `now ${label}`;
});

const isShuffled = computed(() => context.value?.shuffled ?? false);

const shuffleLabel = computed(() => {
  const label = context.value?.label;
  if (!label) return "Shuffle";
  return `Shuffle ${label}`;
});

const isTrackSelected = (id: number) => !abrEnabled.value && activeVariantId.value === id;

const speedLabel = (speed: number) => `${speed}×`;
</script>

<template>
  <div class="vsm" role="dialog" aria-label="Playback settings">
    <p class="vsm-label">Quality</p>

    <p v-if="qualityOptions.length === 0" class="vsm-empty">Loading qualities…</p>

    <template v-else>
      <button
        type="button"
        class="vsm-row"
        :class="{ 'vsm-row-on': abrEnabled }"
        :aria-pressed="abrEnabled"
        @click="store.selectVariant(null)"
      >
        <UIcon name="i-lucide-check" class="vsm-check" />
        <span>Auto</span>
        <span class="vsm-sub">{{ autoSublabel }}</span>
      </button>

      <button
        v-for="track in qualityOptions"
        :key="track.id"
        type="button"
        class="vsm-row"
        :class="{ 'vsm-row-on': isTrackSelected(track.id) }"
        :aria-pressed="isTrackSelected(track.id)"
        @click="store.selectVariant(track.id)"
      >
        <UIcon name="i-lucide-check" class="vsm-check" />
        <span>{{ sizeLabel(track) ?? "Unknown size" }}</span>
        <span class="vsm-sub">{{ formatBitrate(track.bandwidth) }}</span>
      </button>
    </template>

    <div class="vsm-divider" />

    <p class="vsm-label">Speed</p>
    <div class="vsm-segs">
      <button
        v-for="speed in SPEED_OPTIONS"
        :key="speed"
        type="button"
        class="vsm-seg"
        :class="{ 'vsm-seg-on': playbackRate === speed }"
        :aria-pressed="playbackRate === speed"
        @click="store.setPlaybackRate(speed)"
      >
        {{ speedLabel(speed) }}
      </button>
    </div>

    <div class="vsm-divider" />

    <p class="vsm-label">Repeat</p>
    <div class="vsm-segs">
      <button
        v-for="option in REPEAT_OPTIONS"
        :key="option.value"
        type="button"
        class="vsm-seg"
        :class="{ 'vsm-seg-on': repeatMode === option.value }"
        :aria-pressed="repeatMode === option.value"
        @click="store.setRepeatMode(option.value)"
      >
        {{ option.label }}
      </button>
    </div>

    <button
      type="button"
      class="vsm-switch-row"
      :class="{ 'vsm-switch-on': isShuffled }"
      :disabled="orderBusy"
      :aria-pressed="isShuffled"
      @click="store.toggleShuffle()"
    >
      <span class="truncate">{{ shuffleLabel }}</span>
      <BlockSpinner v-if="orderBusy" :size="16" />
      <span v-else class="vsm-switch" aria-hidden="true" />
    </button>
  </div>
</template>

<style scoped>
.vsm {
  width: 18.75rem;
  max-height: 100%;
  overflow-y: auto;
  padding: 0.375rem;
  border-radius: 0.75rem;
  border: 1px solid rgba(255, 255, 255, 0.1);
  background: #18181b;
  box-shadow: 0 16px 40px rgba(0, 0, 0, 0.5);
  color: #e4e4e7;
}

.vsm-label {
  margin: 0;
  padding: 0.625rem 0.625rem 0.375rem;
  font-size: 0.6875rem;
  font-weight: 600;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: #a1a1aa;
}

.vsm-empty {
  margin: 0;
  padding: 0.25rem 0.625rem 0.5rem;
  font-size: 0.8125rem;
  color: #a1a1aa;
}

.vsm-row {
  display: flex;
  align-items: center;
  gap: 0.625rem;
  width: 100%;
  padding: 0.5rem 0.625rem;
  border-radius: 0.5rem;
  font-size: 0.8125rem;
  text-align: left;
  transition: background-color 120ms ease-out;
}

.vsm-row:hover {
  background: rgba(255, 255, 255, 0.06);
}

.vsm-check {
  width: 1rem;
  height: 1rem;
  flex-shrink: 0;
  color: var(--ui-primary);
  visibility: hidden;
}

.vsm-row-on .vsm-check {
  visibility: visible;
}

.vsm-sub {
  margin-left: auto;
  font-size: 0.75rem;
  color: #a1a1aa;
  font-variant-numeric: tabular-nums;
}

.vsm-divider {
  height: 1px;
  margin: 0.25rem 0.375rem;
  background: rgba(255, 255, 255, 0.08);
}

.vsm-segs {
  display: flex;
  gap: 0.25rem;
  padding: 0 0.625rem 0.5rem;
}

.vsm-seg {
  flex: 1;
  height: 2rem;
  border-radius: 0.375rem;
  background: rgba(255, 255, 255, 0.06);
  font-size: 0.75rem;
  color: #d4d4d8;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  transition: background-color 120ms ease-out;
}

.vsm-seg:hover {
  background: rgba(255, 255, 255, 0.1);
}

.vsm-seg-on,
.vsm-seg-on:hover {
  background: var(--ui-primary);
  color: #fff;
}

.vsm-switch-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  width: 100%;
  height: 2.5rem;
  padding: 0 0.625rem;
  border-radius: 0.5rem;
  font-size: 0.8125rem;
  text-align: left;
}

.vsm-switch-row:hover:not(:disabled) {
  background: rgba(255, 255, 255, 0.06);
}

.vsm-switch-row:disabled {
  cursor: not-allowed;
}

.vsm-switch {
  position: relative;
  flex-shrink: 0;
  width: 1.875rem;
  height: 1.125rem;
  border-radius: 9999px;
  background: rgba(255, 255, 255, 0.28);
  transition: background-color 150ms ease-out;
}

.vsm-switch::after {
  content: "";
  position: absolute;
  top: 2px;
  left: 2px;
  width: 0.875rem;
  height: 0.875rem;
  border-radius: 50%;
  background: #fff;
  transition: transform 150ms ease-out;
}

.vsm-switch-on .vsm-switch {
  background: var(--ui-primary);
}

.vsm-switch-on .vsm-switch::after {
  transform: translateX(0.75rem);
}

.vsm button:focus-visible {
  outline: 2px solid var(--ui-primary);
  outline-offset: 2px;
}
</style>
