<script setup lang="ts">
import type { ContextMenuItem } from "@nuxt/ui";

import { storeToRefs } from "pinia";
import { computed, onUnmounted, ref, useTemplateRef } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import MediaEqualizer from "@/components/streaming/overview/MediaEqualizer.vue";
import { useFileThumbnail } from "@/composables/useFileThumbnail";
import { MEDIA_CARD_METADATA_HEIGHT, MEDIA_LIST_ROW_HEIGHT } from "@/features/media/grid-layout";
import { usePlayerStore } from "@/stores/stream-player";
import { formatCount } from "@/utils/count";
import { formatPlaybackTime } from "@/utils/date-formatters";

const {
  file,
  viewMode,
  selected = false,
  selectionMode = false,
  selectedCount = 0,
  progressPercent = null,
  watched = false,
} = defineProps<{
  file: MediaFileDto;
  viewMode: "grid" | "list";
  selected?: boolean;
  selectionMode?: boolean;
  // Size of the selection this card is part of, 0 while it isn't selected.
  selectedCount?: number;
  progressPercent?: number | null;
  watched?: boolean;
}>();

const store = usePlayerStore();
const { activeFile, queueEntries, isPlaying } = storeToRefs(store);

const isActive = computed(() => activeFile.value?.fileId === file.fileId);
const isActivePlaying = computed(() => isActive.value && isPlaying.value);
const isAudio = computed(() => !file.isVideo);
const isVideo = computed(() => file.isVideo);
const typeLabel = computed(() => (isVideo.value ? "Video" : "Audio"));
const typeIcon = computed(() => (isVideo.value ? "i-lucide-file-play" : "i-lucide-music"));

const displayName = computed(() => file.title ?? file.fileName);
const subtitle = computed(() => {
  if (watched) return "Watched";
  return file.artist ?? file.mimeType;
});
const gridSubtitle = computed(() => {
  if (watched) return "Watched";
  return file.artist || file.album || (isVideo.value ? "Video" : "Unknown artist");
});

const showProgress = computed(() => progressPercent !== null && progressPercent > 0 && !watched);

// Version-scoped URLs preserve caching while the shared composable handles retries.
const { thumbnailUrl, thumbnailLoaded, thumbnailErrored, onThumbnailLoad, onThumbnailError } =
  useFileThumbnail(() => ({
    fileId: file.fileId,
    versionId: file.currentVersionId,
    coverUpdatedAt: file.coverUpdatedAt,
  }));

const showSpinner = computed(() => !thumbnailLoaded.value && !thumbnailErrored.value);
const showFallbackIcon = computed(() => thumbnailErrored.value);
const thumbnailImage = useTemplateRef<HTMLImageElement>("thumbnailImage");

// Recycled rows can receive late events from a detached image's pending request.
const isCurrentThumbnail = (event: Event) =>
  event.target === thumbnailImage.value &&
  thumbnailImage.value?.getAttribute("src") === thumbnailUrl.value;

const onArtworkLoad = (event: Event) => {
  if (isCurrentThumbnail(event)) onThumbnailLoad();
};

const onArtworkError = (event: Event) => {
  if (isCurrentThumbnail(event)) onThumbnailError();
};

// Queue state
const queueIndex = computed(() =>
  queueEntries.value.findIndex((entry) => entry.file.fileId === file.fileId),
);
const isQueued = computed(() => queueIndex.value !== -1);

// Border/background follows selection first, then the now-playing state.
const gridBorderClass = computed(() => {
  if (selected) return "border-primary/60 ring-1 ring-primary/40";
  if (isActive.value) return "border-primary/50 ring-1 ring-primary/20";
  return "border-gray-200/70 dark:border-gray-700/70 hover:border-gray-400 dark:hover:border-gray-500";
});

const listRowClass = computed(() => {
  if (selected) return "bg-primary/10 ring-1 ring-inset ring-primary";
  if (isActive.value) return "bg-primary/[0.06] dark:bg-primary/[0.08]";
  return "hover:bg-gray-500/5 dark:hover:bg-white/5";
});

const checkboxVisible = computed(() => selectionMode || selected);

// Phones give the title this column back; rows play on tap, so it only appears when it carries state.
const leadingSlotClass = computed(() => {
  if (checkboxVisible.value || isActive.value) return "flex";

  return "hidden sm:flex";
});

// Context menu
const playlistLabel = computed(() =>
  selectedCount > 1 ? `Add ${formatCount(selectedCount, "song")} to playlist…` : "Add to playlist…",
);

// Playlists only play audio, so a video never gets the entry.
const playlistItems = computed((): ContextMenuItem[] => {
  if (!isAudio.value) return [];

  return [
    {
      label: playlistLabel.value,
      icon: "i-lucide-list-music",
      onSelect: () => emit("addToPlaylist", file),
    },
  ];
});

const editLabel = computed(() => {
  if (selectedCount <= 1) return "Edit metadata…";

  return `Edit metadata of ${formatCount(selectedCount, isVideo.value ? "video" : "song")}…`;
});

const contextItems = computed((): ContextMenuItem[][] => [
  [
    {
      label: "Play",
      icon: "i-lucide-play",
      onSelect: () => emit("select", file),
    },
  ],
  [
    isQueued.value
      ? {
          label: "Remove from queue",
          icon: "i-lucide-list-minus",
          onSelect: () => store.removeFromQueue(queueIndex.value),
        }
      : {
          label: "Add to queue",
          icon: "i-lucide-list-plus",
          onSelect: () => store.addToQueue([file]),
        },
    ...playlistItems.value,
  ],
  [
    {
      label: editLabel.value,
      icon: "i-lucide-pencil",
      onSelect: () => emit("editMetadata", file),
    },
  ],
]);

const emit = defineEmits<{
  addToPlaylist: [file: MediaFileDto];
  editMetadata: [file: MediaFileDto];
  info: [file: MediaFileDto];
  select: [file: MediaFileDto];
  toggle: [file: MediaFileDto, event: MouseEvent];
  longpress: [file: MediaFileDto];
}>();

// Long-press enters selection mode. The press timer loses to any scroll/drag
// movement, and clicks landing right after a long-press are swallowed so the
// release tap does not immediately toggle the card back.
const LONG_PRESS_MS = 400;
const LONG_PRESS_MOVE_PX = 10;
const pressTimer = ref<ReturnType<typeof setTimeout> | null>(null);
const pressOrigin = ref<{ x: number; y: number } | null>(null);
const lastLongPressAt = ref(0);

const clearPressTimer = () => {
  if (pressTimer.value !== null) {
    clearTimeout(pressTimer.value);
    pressTimer.value = null;
  }
  pressOrigin.value = null;
};

onUnmounted(clearPressTimer);

const onPressStart = (event: PointerEvent) => {
  if (event.pointerType === "mouse" && event.button !== 0) return;
  clearPressTimer();
  pressOrigin.value = { x: event.clientX, y: event.clientY };
  pressTimer.value = setTimeout(() => {
    pressTimer.value = null;
    pressOrigin.value = null;
    lastLongPressAt.value = Date.now();
    if (navigator.vibrate) navigator.vibrate(10);
    emit("longpress", file);
  }, LONG_PRESS_MS);
};

const onPressMove = (event: PointerEvent) => {
  if (!pressOrigin.value) return;
  const dx = event.clientX - pressOrigin.value.x;
  const dy = event.clientY - pressOrigin.value.y;
  if (Math.hypot(dx, dy) > LONG_PRESS_MOVE_PX) clearPressTimer();
};

const onCardClick = (event: MouseEvent) => {
  if (Date.now() - lastLongPressAt.value < 500) return;
  if (selectionMode || event.ctrlKey || event.metaKey) emit("toggle", file, event);
  else emit("select", file);
};

const onCardKeydown = (event: KeyboardEvent) => {
  if (event.repeat) return;
  onCardClick(
    new MouseEvent("click", {
      ctrlKey: event.ctrlKey,
      metaKey: event.metaKey,
      shiftKey: event.shiftKey,
    }),
  );
};
</script>

<template>
  <!-- GRID VIEW -->
  <UContextMenu v-if="viewMode === 'grid'" :items="contextItems" class="block w-full min-w-0">
    <div
      role="button"
      tabindex="0"
      :aria-label="`${selectionMode ? 'Select' : 'Play'} ${displayName}`"
      class="group relative w-full cursor-pointer text-left rounded-xl overflow-hidden border transition-colors duration-200 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-primary"
      :class="gridBorderClass"
      @click="onCardClick($event)"
      @keydown.enter.self.prevent="onCardKeydown"
      @keydown.space.self.prevent="onCardKeydown"
      @pointerdown="onPressStart"
      @pointermove="onPressMove"
      @pointerup="clearPressTimer"
      @pointerleave="clearPressTimer"
      @pointercancel="clearPressTimer"
    >
      <div
        class="w-full relative overflow-hidden bg-gray-100 dark:bg-neutral-900"
        :class="isAudio ? 'aspect-square' : 'aspect-video'"
      >
        <img
          v-if="!showFallbackIcon"
          :key="thumbnailUrl"
          ref="thumbnailImage"
          :src="thumbnailUrl"
          :alt="displayName"
          class="absolute inset-0 w-full h-full object-cover"
          :class="{ 'opacity-0': showSpinner }"
          @load="onArtworkLoad"
          @error="onArtworkError"
        />
        <div
          v-if="showSpinner"
          class="absolute inset-0 flex items-center justify-center"
          role="status"
          aria-label="Loading artwork"
        >
          <BlockSpinner :size="20" class="text-gray-600 dark:text-gray-400" />
        </div>
        <div v-if="showFallbackIcon" class="absolute inset-0 flex items-center justify-center">
          <UIcon :name="typeIcon" class="w-8 h-8 text-gray-500 dark:text-gray-400" />
        </div>

        <div
          class="absolute top-2 left-2 rounded-lg p-2 frosted-glass glass-surface-strong transition-opacity duration-150"
          :class="{
            'md:opacity-0 group-hover:opacity-100 group-focus-within:opacity-100': !checkboxVisible,
          }"
          @pointerdown.stop
          @click.stop="emit('toggle', file, $event)"
        >
          <UCheckbox :model-value="selected" :aria-label="`Select ${displayName}`" />
        </div>

        <div
          v-if="!isActive && !selectionMode"
          class="absolute bottom-4 right-4 w-10 h-10 rounded-full frosted-glass glass-surface-strong flex items-center justify-center opacity-0 group-hover:opacity-100 group-focus-visible:opacity-100 transition-opacity duration-150 pointer-events-none"
          aria-hidden="true"
        >
          <UIcon name="i-lucide-play" class="w-5 h-5 icon-solid text-gray-900 dark:text-gray-100" />
        </div>

        <div
          v-if="isVideo && file.duration"
          class="absolute right-2 bottom-2 px-1.5 py-px rounded text-[11px] tabular-nums bg-black/70 text-white pointer-events-none"
        >
          {{ formatPlaybackTime(file.duration) }}
        </div>
        <span
          v-if="showProgress"
          class="absolute left-0 right-0 bottom-0 h-[3px] bg-white/25 pointer-events-none"
          aria-hidden="true"
        >
          <span class="block h-full bg-primary" :style="{ width: `${progressPercent}%` }" />
        </span>
      </div>

      <div
        class="p-4 flex flex-col gap-2 frosted-glass glass-surface"
        :style="{ height: `${MEDIA_CARD_METADATA_HEIGHT}px` }"
      >
        <div class="min-w-0">
          <p
            class="text-sm leading-5 font-semibold truncate m-0"
            :class="isActive ? 'text-primary' : 'text-gray-900 dark:text-gray-100'"
            :title="displayName"
          >
            {{ displayName }}
          </p>
          <p
            class="text-xs leading-5 text-gray-600 dark:text-gray-400 truncate m-0"
            :title="gridSubtitle"
          >
            {{ gridSubtitle }}
          </p>
        </div>
        <div class="flex items-center justify-between gap-2 h-8 shrink-0">
          <div class="flex items-center gap-2 min-w-0">
            <div v-if="isActive && isAudio" class="flex" role="status" aria-label="Now playing">
              <MediaEqualizer :playing="isActivePlaying" class="text-primary" />
            </div>
            <UIcon
              v-else-if="isActive"
              name="i-lucide-eye"
              class="w-4 h-4 text-primary shrink-0"
              :class="isActivePlaying ? 'animate-blink' : ''"
              role="status"
              aria-label="Now playing"
            />
            <span
              v-if="file.duration && !isVideo"
              class="text-xs tabular-nums text-gray-600 dark:text-gray-400"
            >
              {{ formatPlaybackTime(file.duration) }}
            </span>
          </div>
          <button
            v-if="isAudio"
            type="button"
            class="w-8 h-8 shrink-0 flex items-center justify-center rounded-lg text-gray-600 dark:text-gray-400 hover:bg-black/5 dark:hover:bg-white/10 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
            aria-label="View audio analysis"
            title="View audio analysis"
            @pointerdown.stop
            @click.stop="emit('info', file)"
          >
            <UIcon name="i-lucide-info" class="size-4.5" />
          </button>
        </div>
      </div>
    </div>
  </UContextMenu>

  <!-- LIST VIEW -->
  <UContextMenu v-else :items="contextItems" class="block w-full">
    <div
      role="button"
      tabindex="0"
      :aria-label="`${selectionMode ? 'Select' : 'Play'} ${displayName}`"
      class="group grid w-full cursor-pointer grid-cols-[minmax(0,1fr)_36px] items-center gap-2 sm:gap-4 rounded-lg border-b border-gray-200/70 px-3 text-left sm:px-4 transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-primary sm:grid-cols-[minmax(0,1fr)_64px_36px] dark:border-gray-700/70"
      :class="listRowClass"
      :style="{ height: `${MEDIA_LIST_ROW_HEIGHT}px` }"
      @click="onCardClick($event)"
      @keydown.enter.self.prevent="onCardKeydown"
      @keydown.space.self.prevent="onCardKeydown"
      @pointerdown="onPressStart"
      @pointermove="onPressMove"
      @pointerup="clearPressTimer"
      @pointerleave="clearPressTimer"
      @pointercancel="clearPressTimer"
    >
      <div class="flex min-w-0 items-center gap-2 sm:gap-3">
        <div class="w-5 shrink-0 justify-center" :class="leadingSlotClass">
          <span v-if="checkboxVisible" @pointerdown.stop @click.stop="emit('toggle', file, $event)">
            <UCheckbox
              :model-value="selected"
              tabindex="-1"
              aria-label="Select file"
              class="pointer-events-none"
            />
          </span>
          <div v-else-if="isActive && isAudio" class="flex" role="status" aria-label="Now playing">
            <MediaEqualizer :playing="isActivePlaying" class="text-primary" />
          </div>
          <UIcon
            v-else-if="isActive"
            name="i-lucide-eye"
            class="w-4 h-4 text-primary shrink-0"
            :class="isActivePlaying ? 'animate-blink' : ''"
            role="status"
            aria-label="Now playing"
          />
          <UIcon
            v-else
            name="i-lucide-play"
            class="w-4 h-4 icon-solid text-gray-500 transition-colors group-hover:text-gray-700 dark:text-gray-400 dark:group-hover:text-gray-200"
            aria-hidden="true"
          />
        </div>

        <div
          class="relative size-10 shrink-0 overflow-hidden rounded-lg sm:size-11 bg-gray-100 dark:bg-neutral-900"
        >
          <img
            v-if="!showFallbackIcon"
            :key="thumbnailUrl"
            ref="thumbnailImage"
            :src="thumbnailUrl"
            :alt="displayName"
            class="w-full h-full object-cover"
            :class="{ 'opacity-0': showSpinner }"
            @load="onArtworkLoad"
            @error="onArtworkError"
          />
          <div
            v-if="showSpinner"
            class="absolute inset-0 flex items-center justify-center"
            role="status"
            aria-label="Loading artwork"
          >
            <BlockSpinner :size="20" class="text-gray-600 dark:text-gray-400" />
          </div>
          <div v-if="showFallbackIcon" class="w-full h-full flex items-center justify-center">
            <UIcon :name="typeIcon" class="size-5 text-gray-500 dark:text-gray-400" />
          </div>
        </div>

        <div class="min-w-0 flex-1">
          <p
            class="m-0 truncate text-sm font-semibold leading-snug"
            :class="isActive ? 'text-primary' : 'text-gray-900 dark:text-gray-100'"
            :title="displayName"
          >
            {{ displayName }}
          </p>
          <p
            class="m-0 mt-0.5 flex min-w-0 items-baseline gap-2 text-sm text-gray-600 dark:text-gray-400"
          >
            <span class="truncate" :title="subtitle">{{ subtitle }}</span>

            <span v-if="file.duration" class="ml-auto shrink-0 tabular-nums sm:hidden">{{
              formatPlaybackTime(file.duration)
            }}</span>
          </p>
        </div>
      </div>

      <span
        class="hidden text-right text-sm tabular-nums text-gray-600 sm:block dark:text-gray-400"
      >
        <template v-if="file.duration">{{ formatPlaybackTime(file.duration) }}</template>
      </span>

      <div class="flex justify-end">
        <button
          v-if="isAudio"
          type="button"
          class="flex size-9 items-center justify-center rounded-lg text-gray-500 transition-colors hover:bg-gray-500/5 hover:text-gray-700 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary dark:text-gray-400 dark:hover:bg-white/5 dark:hover:text-gray-200"
          aria-label="View audio analysis"
          title="View audio analysis"
          @pointerdown.stop
          @click.stop="emit('info', file)"
        >
          <UIcon name="i-lucide-info" class="w-4 h-4" />
        </button>
      </div>
    </div>
  </UContextMenu>
</template>

<style scoped>
.fade-enter-active {
  transition: opacity 180ms ease-out;
}
.fade-leave-active {
  transition: opacity 120ms ease-in;
}
.fade-enter-from,
.fade-leave-to {
  opacity: 0;
}

@keyframes blink-eye {
  0%,
  100% {
    opacity: 1;
  }
  50% {
    opacity: 0.25;
  }
}
.animate-blink {
  animation: blink-eye 1.2s ease-in-out infinite;
}

@media (prefers-reduced-motion: reduce) {
  .animate-blink {
    animation: none;
  }
}
</style>
