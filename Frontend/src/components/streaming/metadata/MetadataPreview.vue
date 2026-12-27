<script setup lang="ts">
import { computed } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import MediaArtwork from "@/components/streaming/overview/MediaArtwork.vue";
import { coverSeed } from "@/features/media/generated-cover";
import { formatCount } from "@/utils/count";

/** The edited files with the details they are about to get. */
const { files, artist, album, title } = defineProps<{
  files: MediaFileDto[];
  title: string;
  artist: string;
  album: string;
}>();

// Each cover is smaller than the one in front of it and shows a sliver of the same width.
const SONG_STACK = ["z-20 h-24", "z-10 -ml-14 h-20", "-ml-10 h-16"];
const VIDEO_STACK = ["z-20 h-20", "z-10 -ml-22 h-16", "-ml-15 h-12"];

const isVideo = computed(() => files[0]?.isVideo ?? false);

// Songs of one album share a cover, so each album shows once.
const covers = computed(() => {
  const byAlbum = new Map<string, MediaFileDto>();

  for (const file of files) {
    const seed = coverSeed(file);
    if (!byAlbum.has(seed)) byAlbum.set(seed, file);
    if (byAlbum.size === SONG_STACK.length) break;
  }

  return [...byAlbum].map(([seed, file]) => ({ file, seed }));
});

const stackClasses = computed(() => (isVideo.value ? VIDEO_STACK : SONG_STACK));

const heading = computed(() => {
  if (files.length > 1) return formatCount(files.length, isVideo.value ? "video" : "song");

  return title || files[0]?.fileName;
});
</script>

<template>
  <div class="flex items-center gap-4">
    <div class="flex shrink-0 items-center" aria-hidden="true">
      <MediaArtwork
        v-for="({ file, seed }, index) in covers"
        :key="file.fileId"
        :file-id="file.fileId"
        :version-id="file.currentVersionId"
        :mime-type="file.mimeType"
        :cover-updated-at="file.coverUpdatedAt"
        :seed="seed"
        skeleton
        class="rounded-xl shadow-lg ring-2 ring-(--ui-bg)"
        :class="[stackClasses[index], isVideo ? 'aspect-video' : 'aspect-square']"
      />
    </div>

    <div class="min-w-0 flex-1">
      <p
        class="line-clamp-2 text-lg leading-snug font-semibold wrap-break-word text-gray-900 dark:text-gray-100"
      >
        {{ heading }}
      </p>
      <p v-if="artist" class="mt-1 truncate text-sm text-gray-600 dark:text-gray-400">
        {{ artist }}
      </p>
      <p v-if="album" class="truncate text-sm text-gray-600 dark:text-gray-400">{{ album }}</p>
    </div>
  </div>
</template>
