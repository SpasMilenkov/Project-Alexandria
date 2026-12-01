<script setup lang="ts">
import { computed, ref, watch } from "vue";

import type { MediaFileDto } from "@/api/streaming";
import type { VideoResumeCandidate } from "@/features/player/video-resume";

import { useFileThumbnail } from "@/composables/useFileThumbnail";
import { formatPlaybackTime } from "@/utils/date-formatters";

const { candidates } = defineProps<{
  candidates: VideoResumeCandidate[];
}>();

const emit = defineEmits<{
  resume: [file: MediaFileDto];
  restart: [file: MediaFileDto];
}>();

const index = ref(0);

watch(
  () => candidates.length,
  (length) => {
    if (index.value >= length) index.value = 0;
  },
);

const current = computed<VideoResumeCandidate | null>(() => candidates[index.value] ?? null);
const canCycle = computed(() => candidates.length > 1);
const cycleLabel = computed(() => `${index.value + 1} of ${candidates.length}`);

const showPrevious = () => {
  const length = candidates.length;
  if (length === 0) return;
  index.value = (index.value - 1 + length) % length;
};

const showNext = () => {
  const length = candidates.length;
  if (length === 0) return;
  index.value = (index.value + 1) % length;
};

const { thumbnailUrl, thumbnailErrored, onThumbnailLoad, onThumbnailError } = useFileThumbnail(
  () => ({
    fileId: current.value?.file.fileId ?? "",
    versionId: current.value?.file.currentVersionId,
    coverUpdatedAt: current.value?.file.coverUpdatedAt ?? null,
  }),
);

const showArtwork = computed(() => current.value !== null && !thumbnailErrored.value);

const displayName = computed(() => {
  const file = current.value?.file;
  if (!file) return "";
  return file.title ?? file.fileName;
});

const hasProgress = computed(() => current.value?.positionSeconds !== null);

const eyebrow = computed(() => {
  if (hasProgress.value) return "Continue watching";
  return "Suggested";
});

const progressPercent = computed(() => {
  const candidate = current.value;
  const total = candidate?.file.duration ?? 0;
  if (!candidate || candidate.positionSeconds === null || total <= 0) return 0;
  return Math.min(100, Math.max(0, (candidate.positionSeconds / total) * 100));
});

const metaText = computed(() => {
  const candidate = current.value;
  if (!candidate) return "";

  const { file, positionSeconds } = candidate;
  const folder = file.album ?? file.artist;

  if (positionSeconds === null) {
    const parts = [file.duration ? formatPlaybackTime(file.duration) : null, folder, file.year];
    return parts.filter(Boolean).join(" · ");
  }

  const stopped = `stopped at ${formatPlaybackTime(positionSeconds)}`;
  if (!file.duration || file.duration <= 0) return stopped;

  // Whole minutes, at least one: seconds left are noise on a resume card.
  const minutesLeft = Math.max(1, Math.round((file.duration - positionSeconds) / 60));
  const parts = [`${minutesLeft} min left, ${stopped}`, folder];
  return parts.filter(Boolean).join(" · ");
});

const primaryLabel = computed(() => {
  if (hasProgress.value) return "Resume";
  return "Play";
});

const onResume = () => {
  if (current.value) emit("resume", current.value.file);
};

const onRestart = () => {
  if (current.value) emit("restart", current.value.file);
};
</script>

<template>
  <div v-if="current" class="video-hero">
    <img
      v-if="showArtwork"
      :src="thumbnailUrl"
      alt=""
      class="absolute inset-0 h-full w-full object-cover"
      @load="onThumbnailLoad"
      @error="onThumbnailError"
    />
    <span v-else class="absolute inset-0 flex items-center justify-center" aria-hidden="true">
      <UIcon name="i-lucide-file-play" class="h-12 w-12 text-gray-400" />
    </span>

    <div class="hero-panel">
      <p class="hero-eyebrow">{{ eyebrow }}</p>
      <h2 class="hero-title">{{ displayName }}</h2>
      <p class="hero-meta">{{ metaText }}</p>

      <div
        v-if="hasProgress && current.file.duration"
        class="h-1 overflow-hidden rounded-full bg-white/25"
        role="progressbar"
        :aria-valuenow="Math.round(progressPercent)"
        aria-valuemin="0"
        aria-valuemax="100"
        :aria-label="`${Math.round(progressPercent)} percent watched`"
      >
        <div class="h-full rounded-full bg-primary" :style="{ width: `${progressPercent}%` }" />
      </div>

      <div class="mt-1.5 flex flex-wrap gap-2">
        <button type="button" class="hero-btn hero-btn-primary" @click="onResume">
          <UIcon name="i-lucide-play" class="h-4 w-4 icon-solid" />
          {{ primaryLabel }}
        </button>
        <button
          v-if="hasProgress"
          type="button"
          class="hero-btn hero-btn-secondary"
          @click="onRestart"
        >
          Start over
        </button>
      </div>
    </div>

    <div v-if="canCycle" class="hero-cycler">
      <button
        type="button"
        class="hero-cycle-btn"
        aria-label="Previous video"
        @click="showPrevious"
      >
        <UIcon name="i-lucide-chevron-left" class="h-4.5 w-4.5" />
      </button>
      <span class="hero-cycle-count">{{ cycleLabel }}</span>
      <button type="button" class="hero-cycle-btn" aria-label="Next video" @click="showNext">
        <UIcon name="i-lucide-chevron-right" class="h-4.5 w-4.5" />
      </button>
    </div>
  </div>
</template>

<style scoped>
.video-hero {
  position: absolute;
  inset: 0;
  background: #111113;
  color: #fff;
}

.hero-panel {
  position: absolute;
  top: 0;
  bottom: 0;
  left: 0;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  justify-content: center;
  gap: 0.875rem;
  width: min(48%, 35rem);
  padding: 2.5rem 2.75rem;
  background: rgba(0, 0, 0, 0.58);
  -webkit-backdrop-filter: blur(var(--frost-blur));
  backdrop-filter: blur(var(--frost-blur));
}

.hero-eyebrow {
  margin: 0;
  font-size: 0.8125rem;
  color: #d1d5db;
}

.hero-title {
  display: -webkit-box;
  margin: 0;
  overflow: hidden;
  font-size: clamp(1.5rem, 3vw, 2.5rem);
  font-weight: 700;
  line-height: 1.1;
  letter-spacing: -0.02em;
  color: #fff;
  -webkit-line-clamp: 2;
  line-clamp: 2;
  -webkit-box-orient: vertical;
}

.hero-meta {
  margin: 0;
  font-size: 0.875rem;
  color: #d1d5db;
}

.hero-btn {
  display: inline-flex;
  align-items: center;
  gap: 0.5rem;
  height: 2.75rem;
  padding: 0 1.125rem;
  border-radius: 0.5rem;
  font-size: 0.875rem;
  transition:
    background-color 150ms ease-out,
    filter 150ms ease-out;
}

.hero-btn:focus-visible,
.hero-cycle-btn:focus-visible {
  outline: 2px solid var(--ui-primary);
  outline-offset: 2px;
}

.hero-btn-primary {
  background: var(--ui-primary);
  color: #fff;
  font-weight: 600;
}

.hero-btn-primary:hover {
  filter: brightness(1.1);
}

.hero-btn-secondary {
  border: 1px solid rgba(255, 255, 255, 0.3);
  color: #fff;
  font-weight: 500;
}

.hero-btn-secondary:hover {
  background: rgba(255, 255, 255, 0.1);
}

.hero-cycler {
  position: absolute;
  right: 0.875rem;
  bottom: 0.875rem;
  display: flex;
  align-items: center;
  gap: 0.375rem;
  padding: 0.25rem;
  border-radius: 9999px;
  background: rgba(0, 0, 0, 0.55);
  -webkit-backdrop-filter: blur(var(--frost-blur));
  backdrop-filter: blur(var(--frost-blur));
}

.hero-cycle-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 2.25rem;
  height: 2.25rem;
  border-radius: 50%;
  color: #e5e7eb;
  transition: background-color 120ms ease-out;
}

.hero-cycle-btn:hover {
  background: rgba(255, 255, 255, 0.12);
  color: #fff;
}

.hero-cycle-count {
  padding: 0 0.25rem;
  font-size: 0.75rem;
  color: #e5e7eb;
  font-variant-numeric: tabular-nums;
}

@media (max-width: 767px) {
  .hero-panel {
    top: auto;
    right: 0;
    width: 100%;
    padding: 1.25rem 1.25rem 3.75rem;
    gap: 0.625rem;
  }
}
</style>
