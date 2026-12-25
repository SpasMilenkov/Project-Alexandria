<script setup lang="ts">
import { computed } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import { useFileThumbnail } from "@/composables/useFileThumbnail";
import { VIDEO_AUTOPLAY_SECONDS } from "@/stores/player/autoplay-countdown";
import { clamp } from "@/utils/math";

const { seconds, file } = defineProps<{
  seconds: number;
  file: MediaFileDto | null;
}>();

const emit = defineEmits<{
  cancel: [];
  playNow: [];
}>();

const RING_RADIUS = 16;
const RING_CIRCUMFERENCE = 2 * Math.PI * RING_RADIUS;

const { thumbnailUrl, thumbnailErrored, onThumbnailLoad, onThumbnailError } = useFileThumbnail(
  () => ({
    fileId: file?.fileId ?? "",
    versionId: file?.currentVersionId,
    coverUpdatedAt: file?.coverUpdatedAt ?? null,
  }),
);

const showArtwork = computed(() => file !== null && !thumbnailErrored.value);
const displayName = computed(() => file?.title ?? file?.fileName ?? "Next video");

const ringOffset = computed(() => {
  const fraction = clamp(seconds / VIDEO_AUTOPLAY_SECONDS, 0, 1);
  return RING_CIRCUMFERENCE * (1 - fraction);
});
</script>

<template>
  <div class="vac" role="status" aria-live="polite">
    <div class="vac-top">
      <span class="vac-thumb">
        <img
          v-if="showArtwork"
          :src="thumbnailUrl"
          alt=""
          class="absolute inset-0 h-full w-full object-cover"
          @load="onThumbnailLoad"
          @error="onThumbnailError"
        />
        <span class="vac-ring" aria-hidden="true">
          <svg viewBox="0 0 40 40" width="40" height="40">
            <circle cx="20" cy="20" :r="RING_RADIUS" class="vac-ring-track" />
            <circle
              cx="20"
              cy="20"
              :r="RING_RADIUS"
              class="vac-ring-progress"
              :style="{ strokeDasharray: RING_CIRCUMFERENCE, strokeDashoffset: ringOffset }"
            />
          </svg>
          <span class="vac-count">{{ seconds }}</span>
        </span>
      </span>

      <span class="min-w-0">
        <span class="vac-kicker">Up next</span>
        <span class="vac-title">{{ displayName }}</span>
      </span>
    </div>

    <div class="vac-actions">
      <button type="button" class="vac-btn vac-btn-secondary" @click="emit('cancel')">
        Cancel
      </button>
      <button type="button" class="vac-btn vac-btn-primary" @click="emit('playNow')">
        Play now
      </button>
    </div>
  </div>
</template>

<style scoped>
.vac {
  display: flex;
  flex-direction: column;
  gap: 0.625rem;
  width: 18.75rem;
  padding: 0.75rem;
  border-radius: 0.75rem;
  border: 1px solid rgba(255, 255, 255, 0.1);
  background: #18181b;
  box-shadow: 0 16px 40px rgba(0, 0, 0, 0.5);
}

.vac-top {
  display: flex;
  align-items: center;
  gap: 0.75rem;
}

.vac-thumb {
  position: relative;
  flex: 0 0 7rem;
  aspect-ratio: 16 / 9;
  border-radius: 0.375rem;
  overflow: hidden;
  background: #27272a;
}

.vac-ring {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
}

.vac-ring svg {
  transform: rotate(-90deg);
}

.vac-ring-track {
  fill: rgba(0, 0, 0, 0.55);
  stroke: rgba(255, 255, 255, 0.25);
  stroke-width: 3;
}

.vac-ring-progress {
  fill: none;
  stroke: #fff;
  stroke-width: 3;
  stroke-linecap: round;
  transition: stroke-dashoffset 950ms linear;
}

.vac-count {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 0.8125rem;
  font-weight: 600;
  color: #fff;
}

.vac-kicker {
  display: block;
  font-size: 0.75rem;
  color: #a1a1aa;
}

.vac-title {
  display: -webkit-box;
  margin-top: 0.125rem;
  overflow: hidden;
  font-size: 0.8125rem;
  font-weight: 600;
  line-height: 1.35;
  color: #fff;
  -webkit-line-clamp: 2;
  line-clamp: 2;
  -webkit-box-orient: vertical;
}

.vac-actions {
  display: flex;
  gap: 0.375rem;
}

.vac-btn {
  flex: 1;
  height: 2.25rem;
  border-radius: 0.5rem;
  font-size: 0.8125rem;
  transition:
    background-color 120ms ease-out,
    filter 120ms ease-out;
}

.vac-btn:focus-visible {
  outline: 2px solid var(--ui-primary);
  outline-offset: 2px;
}

.vac-btn-secondary {
  background: rgba(255, 255, 255, 0.08);
  color: #e4e4e7;
  font-weight: 500;
}

.vac-btn-secondary:hover {
  background: rgba(255, 255, 255, 0.14);
}

.vac-btn-primary {
  background: var(--ui-primary);
  color: #fff;
  font-weight: 600;
}

.vac-btn-primary:hover {
  filter: brightness(1.1);
}
</style>
