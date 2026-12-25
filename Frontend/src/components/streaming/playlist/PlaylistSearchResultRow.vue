<template>
  <li>
    <div
      role="button"
      tabindex="0"
      :aria-label="`Play ${title}`"
      :aria-current="isPlaying ? 'true' : undefined"
      class="group flex cursor-pointer select-none items-center gap-3 bg-white/40 px-4 py-3 transition-colors glass-surface focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-primary/60 dark:bg-white/3"
      :class="
        isPlaying ? 'bg-primary/5 dark:bg-primary/10' : 'hover:bg-white/60 dark:hover:bg-white/6'
      "
      @click="emit('play')"
      @keydown.enter.self.prevent="emit('play')"
      @keydown.space.self.prevent="emit('play')"
    >
      <!-- Results can't be reordered. The empty grip column keeps them lined up with
           the playlist rows, so the list doesn't shift when a search starts. -->
      <span class="w-4 shrink-0" aria-hidden="true" />

      <div class="flex w-5 shrink-0 items-center justify-center">
        <div v-if="isPlaying" class="flex" role="status" aria-label="Now playing">
          <MediaEqualizer :playing="player.isPlaying" class="text-primary" />
        </div>
        <template v-else>
          <span class="text-xs text-muted group-hover:hidden group-focus-visible:hidden">
            {{ position }}
          </span>
          <UIcon
            name="i-lucide-play"
            class="hidden h-4 w-4 text-primary icon-solid group-hover:block group-focus-visible:block"
          />
        </template>
      </div>

      <div
        class="relative flex h-10 w-10 shrink-0 items-center justify-center overflow-hidden rounded-lg bg-gray-100/80 dark:bg-white/5"
      >
        <UIcon
          v-if="!showArtwork || !thumbnail.thumbnailLoaded.value"
          name="i-lucide-music"
          class="h-4 w-4 text-muted"
        />
        <img
          v-if="showArtwork"
          :src="thumbnail.thumbnailUrl.value"
          alt=""
          loading="lazy"
          decoding="async"
          class="absolute inset-0 h-full w-full object-cover"
          :class="{ invisible: !thumbnail.thumbnailLoaded.value }"
          @load="thumbnail.onThumbnailLoad"
          @error="thumbnail.onThumbnailError"
        />
      </div>

      <div class="min-w-0 flex-1">
        <p
          class="truncate text-sm font-medium"
          :class="isPlaying ? 'text-primary' : 'text-highlighted'"
        >
          {{ title }}
        </p>
        <p v-if="byline" class="truncate text-xs text-muted">{{ byline }}</p>
        <p
          v-if="file.lyricsSnippet"
          class="flex min-w-0 items-center gap-1 text-xs italic text-muted"
          :title="file.lyricsSnippet"
        >
          <UIcon name="i-lucide-mic-vocal" class="h-3 w-3 shrink-0" aria-hidden="true" />
          <span class="sr-only">Matched in lyrics:</span>
          <span class="truncate">{{ file.lyricsSnippet }}</span>
        </p>
      </div>

      <span v-if="file.duration" class="shrink-0 text-xs tabular-nums text-muted">
        {{ formatPlaybackTime(file.duration) }}
      </span>

      <UButton
        icon="i-lucide-x"
        color="neutral"
        variant="ghost"
        size="xs"
        square
        class="shrink-0 justify-center"
        :aria-label="`Remove ${title} from this playlist`"
        @click.stop="emit('remove')"
      />
    </div>
  </li>
</template>

<script setup lang="ts">
import { computed } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import MediaEqualizer from "@/components/streaming/overview/MediaEqualizer.vue";
import { useFileThumbnail } from "@/composables/useFileThumbnail";
import { trackByline } from "@/features/playlists/display";
import { useSettingsStore } from "@/stores/settings";
import { usePlayerStore } from "@/stores/stream-player";
import { formatPlaybackTime } from "@/utils/date-formatters";

const {
  file,
  isPlaying,
  position = undefined,
} = defineProps<{
  file: MediaFileDto;
  isPlaying: boolean;
  position?: number;
}>();

const emit = defineEmits<{
  play: [];
  remove: [];
}>();

const player = usePlayerStore();
const settings = useSettingsStore();

const title = computed(() => file.title ?? file.fileName);
const byline = computed(() => trackByline(file));

const thumbnail = useFileThumbnail(() => ({
  fileId: file.fileId,
  versionId: file.currentVersionId,
  mimeType: file.mimeType,
  coverUpdatedAt: file.coverUpdatedAt,
}));

const showArtwork = computed(
  () =>
    settings.thumbnailsEnabled &&
    thumbnail.canHaveThumbnail.value &&
    !thumbnail.thumbnailErrored.value,
);
</script>
