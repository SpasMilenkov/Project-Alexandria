<script setup lang="ts">
import { computed, ref } from "vue";

import type { HomeWidget } from "@/types/home";

import HomePlayerRecord from "@/components/dashboard/home/widgets/player/HomePlayerRecord.vue";
import { useHomeWidgetPreview, useHomeWidgetThumbnail } from "@/composables/useHomeWidgetPreview";
import { useSeekScrub } from "@/composables/useSeekScrub";
import { HomePlayerStyle } from "@/enums/home-widget";
import { playerSurface } from "@/features/home/widgets/player-surface";
import { sampleCoverColor } from "@/features/media/cover-color";
import { coverSeed, generatedCover } from "@/features/media/generated-cover";
import { useHomeStore } from "@/stores/home";
import { useSettingsStore } from "@/stores/settings";
import { usePlayerStore } from "@/stores/stream-player";
import { formatPlaybackTime } from "@/utils/date-formatters";
import { percentOf } from "@/utils/math";

const { widget } = defineProps<{ widget: HomeWidget }>();

const home = useHomeStore();
const settings = useSettingsStore();
const player = useHomeWidgetPreview()?.player ?? usePlayerStore();
const streamingEnabled = import.meta.env.VITE_STREAMING_ENABLED === "true";

// A music player only. A playing video has its own window, and this card has no room to show it.
const file = computed(() => {
  if (!home.ownerId || player.playbackOwnerId !== home.ownerId) return null;
  if (player.activeFile?.isVideo) return null;

  return player.activeFile;
});

const vinyl = computed(() => widget.options.playerStyle === HomePlayerStyle.Vinyl);

const thumbnail = useHomeWidgetThumbnail(() => ({
  fileId: file.value?.fileId ?? "",
  versionId: file.value?.playbackVersionId ?? file.value?.currentVersionId ?? "",
  mimeType: file.value?.mimeType ?? null,
  coverUpdatedAt: file.value?.coverUpdatedAt,
}));

const showArtwork = computed(
  () =>
    file.value !== null &&
    settings.thumbnailsEnabled &&
    thumbnail.canHaveThumbnail.value &&
    !thumbnail.thumbnailErrored.value,
);

const placeholder = computed(() => generatedCover(file.value ? coverSeed(file.value) : ""));

// Kept until the next cover arrives, so the card does not flash another color between two songs.
const sampledColor = ref<string | null>(null);

const onArtworkLoad = (event: Event) => {
  // The card touches the cover, so a rounded color would show as a seam.
  sampledColor.value = sampleCoverColor(event.target as HTMLImageElement, { exact: true });
  thumbnail.onThumbnailLoad();
};

const onArtworkError = () => {
  sampledColor.value = null;
  thumbnail.onThumbnailError();
};

const surfaceStyle = computed(() => {
  const color = showArtwork.value ? sampledColor.value : null;
  const { surface, ink } = playerSurface(color ?? placeholder.value.base);

  return { "--player-surface": surface, "--player-ink": ink };
});

const title = computed(() => file.value?.title ?? file.value?.fileName ?? "");

const subtitle = computed(
  () => [file.value?.artist, file.value?.album].filter(Boolean).join(" · ") || "Audio",
);

const duration = computed(() => {
  if (!Number.isFinite(player.duration) || player.duration <= 0) return 0;

  return player.duration;
});

const position = computed(() => {
  if (!Number.isFinite(player.currentTime) || player.currentTime < 0) return 0;
  if (duration.value) return Math.min(player.currentTime, duration.value);

  return player.currentTime;
});

const failure = computed(() => player.engineLoadError ?? player.error?.message ?? null);

const disabled = computed(
  () =>
    !streamingEnabled || !file.value || home.isEditing || player.orderBusy || !player.engineReady,
);

const loading = computed(
  () => !failure.value && (!player.engineReady || player.orderBusy || player.engineBuffering),
);

const playLabel = computed(() => (player.isPlaying ? "Pause" : "Play"));
const spinning = computed(() => player.isPlaying && !player.engineBuffering && !failure.value);

const control = (action: "togglePlay" | "previous" | "next") => {
  if (disabled.value) return;
  if (action === "previous" && !player.hasPrevious) return;
  if (action === "next" && !player.hasNext) return;

  void player[action]();
};

const {
  shownSeconds: seekSeconds,
  onRangeInput: onSeekInput,
  onRangeChange: onSeekChange,
} = useSeekScrub({
  currentTime: position,
  seek: (seconds) => {
    if (disabled.value || failure.value || !duration.value) return;

    player.seek(Math.max(0, Math.min(duration.value, seconds)));
  },
});

const progress = computed(() => percentOf(seekSeconds.value, duration.value));
</script>

<template>
  <div class="player-card min-h-0 min-w-0 flex-1">
    <div
      v-if="streamingEnabled && file"
      class="player-face relative flex h-full overflow-hidden"
      :class="{ 'pointer-events-none': home.isEditing, 'player-vinyl': vinyl }"
      :style="surfaceStyle"
      data-home-player
      :data-player-style="widget.options.playerStyle"
    >
      <div class="player-artwork relative min-h-0 min-w-0 overflow-hidden">
        <HomePlayerRecord
          v-if="vinyl"
          class="player-disc"
          :src="showArtwork ? thumbnail.thumbnailUrl.value : null"
          :loaded="thumbnail.thumbnailLoaded.value"
          :spinning="spinning"
          icon="i-lucide-music"
          @load="onArtworkLoad"
          @error="onArtworkError"
        />

        <template v-else>
          <span
            class="player-placeholder absolute inset-0"
            :style="{ background: placeholder.background }"
          />

          <img
            v-if="showArtwork"
            :src="thumbnail.thumbnailUrl.value"
            alt=""
            decoding="async"
            class="absolute inset-0 h-full w-full object-cover"
            :class="{ invisible: !thumbnail.thumbnailLoaded.value }"
            @load="onArtworkLoad"
            @error="onArtworkError"
          />
        </template>
      </div>

      <div class="player-details relative min-w-0">
        <div class="player-track min-w-0">
          <p class="player-title font-bold" :title="title">{{ title }}</p>
          <p class="player-subtitle truncate" :title="subtitle">{{ subtitle }}</p>
        </div>

        <div v-if="!failure" class="player-progress">
          <input
            type="range"
            min="0"
            :max="duration || 1"
            step="1"
            :value="seekSeconds"
            :disabled="disabled || Boolean(failure) || !duration"
            :tabindex="home.isEditing ? -1 : undefined"
            aria-label="Seek playback"
            :aria-valuetext="`${formatPlaybackTime(seekSeconds)} of ${duration ? formatPlaybackTime(duration) : 'unknown duration'}`"
            class="player-seek block w-full"
            :style="{ '--player-progress': `${progress}%` }"
            @input="onSeekInput"
            @change="onSeekChange"
          />

          <div class="player-times flex justify-between gap-2 text-xs tabular-nums">
            <span>{{ formatPlaybackTime(seekSeconds) }}</span>
            <span>{{ duration ? formatPlaybackTime(duration) : "--:--" }}</span>
          </div>
        </div>

        <div class="player-controls flex items-center">
          <UButton
            color="neutral"
            variant="ghost"
            icon="i-lucide-skip-back"
            :ui="{ leadingIcon: 'icon-solid' }"
            aria-label="Previous"
            :disabled="disabled || !player.hasPrevious"
            class="player-skip size-10 shrink-0 justify-center rounded-full"
            @click="control('previous')"
          />

          <UButton
            color="neutral"
            variant="solid"
            :icon="player.isPlaying ? 'i-lucide-pause' : 'i-lucide-play'"
            :ui="{ leadingIcon: loading ? '' : 'icon-solid' }"
            :loading="loading"
            :aria-label="playLabel"
            :disabled="disabled"
            class="player-play shrink-0 justify-center rounded-full"
            @click="control('togglePlay')"
          />

          <UButton
            color="neutral"
            variant="ghost"
            icon="i-lucide-skip-forward"
            :ui="{ leadingIcon: 'icon-solid' }"
            aria-label="Next"
            :disabled="disabled || !player.hasNext"
            class="player-skip size-10 shrink-0 justify-center rounded-full"
            @click="control('next')"
          />
        </div>

        <p v-if="failure" role="alert" class="player-error truncate text-xs" :title="failure">
          {{ failure }}
        </p>
      </div>
    </div>

    <div
      v-else
      class="player-empty flex h-full flex-col items-center justify-center gap-2 p-2 text-center"
    >
      <UIcon
        name="i-lucide-music"
        class="player-empty-icon size-8 text-gray-400 dark:text-gray-600"
        aria-hidden="true"
      />
      <p class="text-sm font-medium text-gray-900 dark:text-gray-100">
        {{ streamingEnabled ? "Nothing playing" : "Streaming is unavailable" }}
      </p>
      <p
        v-if="streamingEnabled"
        class="player-empty-description text-sm text-gray-600 dark:text-gray-400"
      >
        Start music from your library.
      </p>

      <UButton
        v-if="streamingEnabled"
        to="/streaming/music"
        color="neutral"
        variant="outline"
        :class="{ 'pointer-events-none': home.isEditing }"
        :disabled="home.isEditing"
        >Music</UButton
      >
    </div>
  </div>
</template>

<style scoped>
.player-card {
  container: player-card / size;
}

.player-face {
  --play: 3.5rem;
  flex-direction: column;
  color: var(--player-ink);
  background: var(--player-surface);
  transition: background-color 300ms ease-out;
}

/* The cover takes what the details leave, and stops growing once it is square. */
.player-artwork {
  container-type: size;
  flex: 1000 1 0;
  width: 100%;
  max-height: 100cqw;
}

.player-disc {
  position: absolute;
  inset: 0;
  width: min(100cqw - 3rem, 100cqh - 2rem);
  margin: auto;
}

.player-vinyl .player-artwork {
  max-height: none;
}

.player-details {
  display: flex;
  flex: 1 0 auto;
  flex-direction: column;
  justify-content: center;
  gap: 0.75rem;
  padding: 1rem;
}

.player-vinyl .player-details {
  flex-grow: 0;
  padding-top: 0;
}

.player-title {
  display: -webkit-box;
  overflow: hidden;
  -webkit-box-orient: vertical;
  -webkit-line-clamp: 1;
  overflow-wrap: anywhere;
  /* Room for descenders, which the clamp would cut off. */
  padding-bottom: 0.12em;
  margin-bottom: -0.12em;
  font-size: clamp(1rem, 6cqw, 1.5rem);
  line-height: 1.2;
  letter-spacing: -0.02em;
}

.player-subtitle {
  margin-top: 0.125rem;
  font-size: clamp(0.8125rem, 4cqw, 1rem);
}

.player-controls {
  gap: 0.75rem;
}

.player-play {
  width: var(--play);
  height: var(--play);
  color: var(--player-surface);
  background: var(--player-ink);
}

.player-play:hover,
.player-play:active {
  background: color-mix(in srgb, var(--player-ink) 86%, var(--player-surface));
}

.player-skip {
  color: var(--player-ink);
}

.player-skip:hover,
.player-skip:active {
  background: color-mix(in srgb, var(--player-ink) 14%, transparent);
}

.player-seek {
  --track: color-mix(in srgb, var(--player-ink) 30%, transparent);
  appearance: none;
  height: 1.5rem;
  background: transparent;
  cursor: pointer;
}

.player-seek:disabled {
  cursor: default;
}

.player-seek:focus-visible {
  outline: 2px solid var(--player-ink);
  outline-offset: 2px;
  border-radius: 0.5rem;
}

/* WebKit has no separate element for the played part, so a hard color stop draws it. */
.player-seek::-webkit-slider-runnable-track {
  height: 4px;
  border-radius: 999px;
  background: linear-gradient(
    to right,
    var(--player-ink) var(--player-progress),
    var(--track) var(--player-progress)
  );
}

.player-seek::-moz-range-track {
  height: 4px;
  border-radius: 999px;
  background: var(--track);
}

.player-seek::-moz-range-progress {
  height: 4px;
  border-radius: 999px;
  background: var(--player-ink);
}

.player-seek::-webkit-slider-thumb {
  appearance: none;
  width: 12px;
  height: 12px;
  margin-top: -4px;
  border-radius: 50%;
  background: var(--player-ink);
}

.player-seek::-moz-range-thumb {
  width: 12px;
  height: 12px;
  border: 0;
  border-radius: 50%;
  background: var(--player-ink);
}

/* Small cards: the cover fills the tile above one solid strip, with the seek bar on the seam. */
@container player-card (max-height: 299px) {
  .player-face {
    --play: 2.5rem;
  }

  .player-artwork {
    max-height: none;
  }

  .player-details,
  .player-vinyl .player-details {
    display: grid;
    flex: none;
    grid-template-columns: minmax(0, 1fr) auto;
    align-items: center;
    gap: 0 0.5rem;
    padding: 0.625rem 0.5rem 0.5rem 0.75rem;
  }

  .player-title {
    font-size: 0.875rem;
  }

  .player-subtitle {
    margin-top: 0;
    font-size: 0.75rem;
  }

  .player-progress {
    position: absolute;
    inset: -0.5rem 0 auto;
  }

  .player-seek {
    height: 1rem;
  }

  .player-seek::-webkit-slider-runnable-track {
    border-radius: 0;
  }

  .player-seek::-moz-range-track,
  .player-seek::-moz-range-progress {
    border-radius: 0;
  }

  .player-times {
    display: none;
  }

  .player-controls {
    gap: 0.25rem;
  }

  .player-error {
    grid-column: 1 / -1;
  }

  /* The record is larger than its space and sinks behind the strip. */
  .player-disc {
    inset: 0.5rem 0 auto;
    width: max(100cqh - 1rem, min(100cqw - 2.5rem, 170cqh));
  }

  .player-empty-icon,
  .player-empty-description {
    display: none;
  }
}

@container player-card (max-height: 299px) and (max-width: 259px) {
  .player-skip {
    display: none;
  }
}

@container player-card (min-aspect-ratio: 5 / 4) and (min-width: 340px) {
  .player-face {
    flex-direction: row;
    align-items: stretch;
  }

  .player-artwork,
  .player-vinyl .player-artwork {
    flex: none;
    width: min(100cqh, 50cqw);
    height: 100%;
    max-height: none;
  }

  .player-disc {
    inset: 0;
    width: min(100cqw - 2.5rem, 100cqh - 2rem);
  }

  .player-details,
  .player-vinyl .player-details {
    display: flex;
    flex: 1 1 0;
    gap: min(3cqh, 1rem);
    align-items: stretch;
    padding: min(6cqh, 2rem) min(4cqw, 2.5rem);
  }

  .player-title {
    -webkit-line-clamp: 2;
    font-size: clamp(1rem, min(4.5cqw, 11cqh), 3rem);
    line-height: 1.1;
  }

  .player-subtitle {
    font-size: clamp(0.8125rem, min(2.4cqw, 5cqh), 1.25rem);
  }

  .player-progress {
    position: static;
  }
}

/* A low, wide card lines the controls up beside the title. */
@container player-card (min-aspect-ratio: 5 / 4) and (min-width: 340px) and (max-height: 199px) {
  .player-artwork,
  .player-vinyl .player-artwork {
    width: min(100cqh, 40cqw);
  }

  .player-disc {
    width: calc(100cqh - 1.5rem);
  }

  .player-details,
  .player-vinyl .player-details {
    display: grid;
    align-content: center;
    align-items: center;
    gap: 0.5rem;
    padding: 0.5rem 1rem;
  }

  .player-title {
    -webkit-line-clamp: 1;
    font-size: clamp(0.875rem, 3.2cqw, 1.5rem);
    line-height: 1.25;
  }

  .player-progress {
    grid-row: 2;
    grid-column: 1 / -1;
  }

  .player-seek::-webkit-slider-runnable-track {
    border-radius: 999px;
  }

  .player-seek::-moz-range-track,
  .player-seek::-moz-range-progress {
    border-radius: 999px;
  }
}

@container player-card (min-aspect-ratio: 5 / 4) and (min-width: 340px) and (max-width: 479px) and (max-height: 199px) {
  .player-skip {
    display: none;
  }
}

@media (prefers-reduced-motion: reduce) {
  .player-face {
    transition: none;
  }
}
</style>
