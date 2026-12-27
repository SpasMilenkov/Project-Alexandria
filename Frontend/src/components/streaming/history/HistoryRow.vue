<script setup lang="ts">
import { computed } from "vue";
import { RouterLink } from "vue-router";

import type { StreamHistoryResponse } from "@/api/streaming";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import MediaArtwork from "@/components/streaming/overview/MediaArtwork.vue";
import { coverSeed } from "@/features/media/generated-cover";
import { historySubtitle } from "@/features/media/history";
import { usePlayerStore } from "@/stores/stream-player";
import { formatCount } from "@/utils/count";
import { formatClockTime, formatDateTime, formatDuration } from "@/utils/date-formatters";

const { entry, isStarting } = defineProps<{
  entry: StreamHistoryResponse;
  isStarting: boolean;
}>();

const emit = defineEmits<{ play: [] }>();

const player = usePlayerStore();

const isActive = computed(() => player.activeFile?.fileId === entry.fileId);
const isPlaying = computed(() => isActive.value && player.isPlaying);

const plays = computed(() => {
  if (entry.qualifiedPlayCount === 0) return "Brief listen";

  return formatCount(entry.qualifiedPlayCount, "play");
});
</script>

<template>
  <li
    class="group grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 px-4 py-2 text-sm transition-colors hover:bg-black/[0.02] @3xl:grid-cols-[minmax(0,3fr)_minmax(0,2fr)_6rem_8rem_5rem] @3xl:gap-x-6 dark:hover:bg-white/[0.03]"
  >
    <div class="flex min-w-0 items-center gap-3">
      <button
        type="button"
        class="group/play relative size-9 shrink-0 rounded-md after:absolute after:-inset-1.5 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
        :aria-label="`${isPlaying ? 'Pause' : 'Play'} ${entry.title}`"
        :disabled="isStarting || player.orderBusy"
        @click="emit('play')"
      >
        <MediaArtwork
          :file-id="entry.fileId"
          :version-id="entry.currentVersionId ?? undefined"
          :cover-updated-at="entry.coverUpdatedAt"
          :seed="coverSeed({ fileId: entry.fileId, artist: entry.artist, album: entry.album })"
          skeleton
          class="size-9 rounded-md"
        >
          <span
            class="absolute inset-0 flex items-center justify-center bg-gray-950/55 text-white transition-opacity duration-150 group-hover:opacity-100 group-focus-visible/play:opacity-100 pointer-coarse:opacity-100"
            :class="isActive || isStarting ? 'opacity-100' : 'opacity-0'"
          >
            <BlockSpinner v-if="isStarting" :size="14" aria-hidden="true" />
            <UIcon v-else-if="isPlaying" name="i-lucide-pause" class="size-4 icon-solid" />
            <UIcon v-else name="i-lucide-play" class="size-4 icon-solid" />
          </span>
        </MediaArtwork>
      </button>

      <div class="min-w-0">
        <span
          v-if="entry.isVideo"
          class="block truncate font-medium text-gray-900 dark:text-gray-100"
          :title="entry.title"
          >{{ entry.title }}</span
        >
        <RouterLink
          v-else
          :to="{ name: 'track-details', params: { fileId: entry.fileId } }"
          class="block truncate font-medium text-gray-900 underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-primary dark:text-gray-100"
          :title="entry.title"
          >{{ entry.title }}</RouterLink
        >

        <span class="block truncate text-xs text-gray-600 dark:text-gray-400">
          {{ historySubtitle(entry) }}
        </span>
      </div>
    </div>

    <span
      class="hidden truncate text-gray-600 @3xl:block dark:text-gray-400"
      :title="entry.album ?? undefined"
    >
      {{ entry.album }}
    </span>

    <span
      class="hidden whitespace-nowrap text-right tabular-nums text-gray-600 @3xl:block dark:text-gray-400"
    >
      {{ plays }}
    </span>

    <span
      class="hidden whitespace-nowrap text-right tabular-nums text-gray-600 @3xl:block dark:text-gray-400"
    >
      {{ formatDuration(entry.totalListenedSeconds) }} listened
    </span>

    <time
      :datetime="entry.lastAccessedAt"
      :title="formatDateTime(entry.lastAccessedAt)"
      class="whitespace-nowrap text-right text-xs tabular-nums text-gray-600 @3xl:text-sm dark:text-gray-400"
      >{{ formatClockTime(entry.lastAccessedAt) }}</time
    >
  </li>
</template>
