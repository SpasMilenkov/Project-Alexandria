<script setup lang="ts">
import { computed } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { useFileThumbnail } from "@/composables/useFileThumbnail";

const { file, positionSeconds } = defineProps<{
  file: MediaFileDto;
  positionSeconds: number;
}>();

const emit = defineEmits<{
  select: [file: MediaFileDto];
}>();

const { thumbnailUrl, thumbnailLoaded, thumbnailErrored, onThumbnailLoad, onThumbnailError } =
  useFileThumbnail(() => ({
    fileId: file.fileId,
    versionId: file.currentVersionId,
    coverUpdatedAt: file.coverUpdatedAt ?? null,
  }));

const showArtwork = computed(() => !thumbnailErrored.value);
const showSpinner = computed(() => !thumbnailLoaded.value && !thumbnailErrored.value);

const displayName = computed(() => file.title ?? file.fileName);
const subtitle = computed(() => file.album ?? file.artist ?? "Video");

const progressPercent = computed(() => {
  if (!file.duration || file.duration <= 0) return 0;
  return Math.min(100, Math.max(0, (positionSeconds / file.duration) * 100));
});

const leftLabel = computed(() => {
  if (!file.duration || file.duration <= 0) return null;
  const minutes = Math.max(1, Math.round((file.duration - positionSeconds) / 60));
  return `${minutes} min left`;
});
</script>

<template>
  <button
    type="button"
    class="flex min-w-0 flex-col gap-2 rounded-xl p-1.5 text-left transition-colors hover:bg-black/5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary dark:hover:bg-white/5"
    :aria-label="`Resume ${displayName}`"
    @click="emit('select', file)"
  >
    <span
      class="relative block aspect-video w-full overflow-hidden rounded-lg bg-gray-100 dark:bg-neutral-900"
    >
      <img
        v-if="showArtwork"
        :src="thumbnailUrl"
        alt=""
        loading="lazy"
        class="absolute inset-0 h-full w-full object-cover"
        :class="{ 'opacity-0': showSpinner }"
        @load="onThumbnailLoad"
        @error="onThumbnailError"
      />
      <span
        v-if="showSpinner"
        class="absolute inset-0 flex items-center justify-center"
        role="status"
        aria-label="Loading artwork"
      >
        <BlockSpinner :size="18" class="text-gray-600 dark:text-gray-400" />
      </span>
      <span
        v-if="thumbnailErrored"
        class="absolute inset-0 flex items-center justify-center"
        aria-hidden="true"
      >
        <UIcon name="i-lucide-file-play" class="h-7 w-7 text-gray-500 dark:text-gray-400" />
      </span>
      <span
        v-if="leftLabel"
        class="absolute right-1.5 bottom-2 rounded bg-black/75 px-1.5 py-px text-[11px] text-white tabular-nums"
      >
        {{ leftLabel }}
      </span>
      <span class="absolute right-0 bottom-0 left-0 h-[3px] bg-white/40" aria-hidden="true">
        <span class="block h-full bg-primary" :style="{ width: `${progressPercent}%` }" />
      </span>
    </span>

    <span class="min-w-0 px-0.5">
      <span
        class="line-clamp-2 block text-[13px] leading-snug font-semibold text-gray-900 dark:text-gray-100"
      >
        {{ displayName }}
      </span>
      <span class="mt-0.5 block truncate text-xs text-gray-600 dark:text-gray-400">
        {{ subtitle }}
      </span>
    </span>
  </button>
</template>
