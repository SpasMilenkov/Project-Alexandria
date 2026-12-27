<script setup lang="ts">
import { storeToRefs } from "pinia";
import { computed } from "vue";

import type { MediaFileDto } from "@/api/streaming";
import type { UpNextItem } from "@/stores/player/types";

import { isWatchedEntry, progressPercentOf, useVideoHistory } from "@/composables/useVideoHistory";
import { usePlayerStore } from "@/stores/stream-player";

import VideoUpNextRow from "./VideoUpNextRow.vue";

const {
  entries,
  hasActiveVideo = false,
  suggested = [],
  contextLabel = "Video library",
} = defineProps<{
  entries: UpNextItem[];
  hasActiveVideo?: boolean;
  suggested?: MediaFileDto[];
  contextLabel?: string;
}>();

const emit = defineEmits<{
  select: [file: MediaFileDto];
}>();

// One column beside the player, several when the list spans the page.
const ROWS_CLASS = "grid grid-cols-[repeat(auto-fill,minmax(min(100%,20rem),1fr))] gap-x-2";

const store = usePlayerStore();
const { videoAutoplay } = storeToRefs(store);
const { historyByFileId } = useVideoHistory();

const queuedItems = computed(() => entries.filter((item) => item.kind === "queue"));
const contextItems = computed(() => entries.filter((item) => item.kind === "context"));

const heading = computed(() => {
  if (hasActiveVideo) return "Up next";
  return "Suggested";
});

const headingCount = computed(() => {
  if (hasActiveVideo) return entries.length;
  return suggested.length;
});

const autoplayHint = computed(() => {
  if (!hasActiveVideo) return "";
  if (videoAutoplay.value) return "Autoplay on";
  return "Autoplay off";
});

const progressFor = (file: MediaFileDto): number | null =>
  progressPercentOf(historyByFileId.value.get(file.fileId), file.duration);

const watchedFor = (file: MediaFileDto): boolean =>
  isWatchedEntry(historyByFileId.value.get(file.fileId));

const playQueued = (item: UpNextItem) => {
  void store.skipToQueue(item.queueIndex);
};

const playContext = (item: UpNextItem) => {
  void store.jumpTo(item.position);
};

const clearQueue = () => store.clearQueue();
const selectSuggested = (file: MediaFileDto) => emit("select", file);
</script>

<template>
  <div class="flex h-full min-h-0 flex-col">
    <div
      class="flex items-center gap-2 border-b border-gray-200/70 px-4 py-3 dark:border-gray-700/70"
    >
      <span class="text-sm font-semibold text-gray-900 dark:text-gray-100">{{ heading }}</span>
      <span
        class="rounded-full bg-black/5 px-2 text-xs text-gray-600 tabular-nums dark:bg-white/5 dark:text-gray-400"
      >
        {{ headingCount }}
      </span>
      <span class="flex-1" />
      <span class="text-xs text-gray-600 dark:text-gray-400">{{ autoplayHint }}</span>
    </div>

    <div class="min-h-0 flex-1 overflow-y-auto px-2 pt-1 pb-2">
      <template v-if="hasActiveVideo && queuedItems.length > 0">
        <div class="flex items-center justify-between px-2 pt-2 pb-1">
          <p class="text-xs text-gray-600 dark:text-gray-400">Your queue</p>
          <button
            type="button"
            class="rounded px-1.5 py-0.5 text-xs text-gray-600 transition-colors hover:bg-black/5 hover:text-gray-900 dark:text-gray-400 dark:hover:bg-white/5 dark:hover:text-gray-100"
            @click="clearQueue"
          >
            Clear
          </button>
        </div>
        <div :class="ROWS_CLASS">
          <VideoUpNextRow
            v-for="item in queuedItems"
            :key="`q-${item.queueIndex}`"
            :file="item.file"
            :progress-percent="progressFor(item.file)"
            :watched="watchedFor(item.file)"
            @select="playQueued(item)"
          />
        </div>
      </template>

      <template v-if="hasActiveVideo && contextItems.length > 0">
        <p class="px-2 pt-2 pb-1 text-xs text-gray-600 dark:text-gray-400">
          From {{ contextLabel }}
        </p>
        <div :class="ROWS_CLASS">
          <VideoUpNextRow
            v-for="item in contextItems"
            :key="`c-${item.position}`"
            :file="item.file"
            :progress-percent="progressFor(item.file)"
            :watched="watchedFor(item.file)"
            @select="playContext(item)"
          />
        </div>
      </template>

      <template v-if="!hasActiveVideo">
        <div :class="ROWS_CLASS">
          <VideoUpNextRow
            v-for="file in suggested"
            :key="file.fileId"
            :file="file"
            :progress-percent="progressFor(file)"
            :watched="watchedFor(file)"
            @select="selectSuggested(file)"
          />
        </div>
      </template>

      <p
        v-if="hasActiveVideo && entries.length === 0"
        class="px-2 py-4 text-xs text-gray-600 dark:text-gray-400"
      >
        Nothing queued after this video.
      </p>
      <p
        v-if="!hasActiveVideo && suggested.length === 0"
        class="px-2 py-4 text-xs text-gray-600 dark:text-gray-400"
      >
        You are all caught up.
      </p>
    </div>
  </div>
</template>
