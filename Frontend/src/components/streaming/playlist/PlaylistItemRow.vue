<template>
  <div
    :draggable="true"
    class="group flex items-center gap-3 px-4 py-3 bg-white/40 dark:bg-white/3 transition-colors select-none glass-surface"
    :class="{
      'opacity-40': isDragging,
      'bg-primary/5 dark:bg-primary/10': isDragOver || isPlaying,
      'hover:bg-white/60 dark:hover:bg-white/6': !isDragging && !isPlaying && !item.isInTrash,
    }"
    :aria-current="isPlaying ? 'true' : undefined"
    :aria-disabled="item.isInTrash ? 'true' : undefined"
    @dragstart="onDragStart"
    @dragend="onDragEnd"
    @dragover.prevent="onDragOver"
    @dragleave="onDragLeave"
    @drop.prevent="onDrop"
    @click.stop="play"
  >
    <UIcon
      name="i-lucide-grip-vertical"
      class="w-4 h-4 text-muted cursor-grab active:cursor-grabbing shrink-0"
    />

    <!-- Position number hides on hover, play button takes its place.
         The now-playing track keeps the equalizer visible instead, and a
         track in the trash keeps its number because it can't be played. -->
    <div class="w-5 shrink-0 flex items-center justify-center">
      <div v-if="isPlaying" class="flex" role="status" aria-label="Now playing">
        <MediaEqualizer :playing="player.isPlaying" class="text-primary" />
      </div>
      <template v-else>
        <span
          class="text-xs text-muted text-right"
          :class="{ 'group-hover:hidden': !item.isInTrash }"
        >
          {{ item.position + 1 }}
        </span>
        <button
          v-if="!item.isInTrash"
          class="hidden group-hover:flex items-center justify-center text-gray-500 dark:text-white/50 hover:text-primary dark:hover:text-primary transition-colors"
          @click.stop="play"
        >
          <UIcon name="i-lucide-play" class="w-4 h-4 icon-solid" />
        </button>
      </template>
    </div>

    <div
      class="relative w-10 h-10 rounded-lg overflow-hidden shrink-0 bg-gray-100/80 dark:bg-white/5"
      :class="{ 'grayscale opacity-50': item.isInTrash }"
    >
      <img
        v-if="showThumbnail"
        :src="thumbUrl"
        :alt="title"
        loading="lazy"
        decoding="async"
        class="h-full w-full object-cover"
        @error="thumbErrored = true"
      />
      <div v-else class="flex h-full w-full items-center justify-center">
        <UIcon
          :name="isVideo ? 'i-lucide-file-play' : 'i-lucide-music'"
          class="w-4 h-4 text-muted shrink-0"
        />
      </div>
    </div>

    <div class="flex-1 min-w-0">
      <p class="text-sm font-medium truncate" :class="titleColor">{{ title }}</p>
      <p v-if="byline" class="text-xs text-muted truncate">{{ byline }}</p>
    </div>

    <UTooltip v-if="item.isInTrash" text="Restore the file from the trash to play it">
      <UBadge
        icon="i-lucide-trash-2"
        role="img"
        aria-label="In trash"
        color="neutral"
        variant="subtle"
        size="lg"
        class="shrink-0 p-1.5"
        :ui="{ leadingIcon: 'size-4' }"
      />
    </UTooltip>

    <span v-if="item.duration" class="shrink-0 text-xs tabular-nums text-muted">
      {{ formatPlaybackTime(item.duration) }}
    </span>

    <UButton
      icon="i-lucide-x"
      color="neutral"
      variant="ghost"
      size="xs"
      class="shrink-0"
      @click.stop="emit('remove')"
    />
  </div>
</template>

<script setup lang="ts">
import { computed, ref } from "vue";

import type { PlaylistItemResponse } from "@/api/playlist";

import { fileApi } from "@/api/file";
import MediaEqualizer from "@/components/streaming/overview/MediaEqualizer.vue";
import { trackByline } from "@/features/playlists/display";
import { useSettingsStore } from "@/stores/settings";
import { usePlayerStore } from "@/stores/stream-player";
import { formatPlaybackTime } from "@/utils/date-formatters";
import { isThumbnailSupportedMimeType } from "@/utils/files/mimetype";

const { item, draggedItemId, isPlaying } = defineProps<{
  item: PlaylistItemResponse;
  draggedItemId: string | null;
  isPlaying?: boolean;
}>();

const emit = defineEmits<{
  remove: [];
  play: [];
  dragStart: [id: string];
  dragEnd: [];
  dragOver: [id: string];
  drop: [targetId: string];
}>();

const player = usePlayerStore();

const title = computed(() => item.title ?? item.fileName);
const byline = computed(() => trackByline(item));

const titleColor = computed(() => {
  if (isPlaying) return "text-primary";
  if (item.isInTrash) return "text-muted";

  return "text-highlighted";
});

const play = () => {
  if (!item.isInTrash) emit("play");
};

const isVideo = computed(() => item.mimeType.startsWith("video/"));
const isDragging = computed(() => draggedItemId === item.id);
const isDragOver = ref(false);

const settingsStore = useSettingsStore();
const thumbErrored = ref(false);
const canHaveThumbnail = computed(() => isThumbnailSupportedMimeType(item.mimeType));
const showThumbnail = computed(
  () => settingsStore.thumbnailsEnabled && canHaveThumbnail.value && !thumbErrored.value,
);
const thumbUrl = computed(() => fileApi.getThumbnailUrl(item.fileId));

const onDragStart = (e: DragEvent) => {
  e.dataTransfer?.setData("text/plain", item.id);
  emit("dragStart", item.id);
};

const onDragEnd = () => {
  isDragOver.value = false;
  emit("dragEnd");
};

const onDragOver = () => {
  if (draggedItemId !== item.id) {
    isDragOver.value = true;
    emit("dragOver", item.id);
  }
};

const onDragLeave = () => {
  isDragOver.value = false;
};

const onDrop = () => {
  isDragOver.value = false;
  emit("drop", item.id);
};
</script>
