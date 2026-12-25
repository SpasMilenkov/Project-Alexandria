<template>
  <section aria-label="Search results" :aria-busy="search.asyncStatus.value === 'loading'">
    <UAlert
      v-if="search.status.value === 'error'"
      icon="i-lucide-circle-alert"
      color="error"
      variant="subtle"
      title="Couldn't search this playlist"
      :actions="[{ color: 'neutral', label: 'Try again', onClick: () => search.refetch() }]"
    />

    <div v-else-if="isWaiting" class="flex justify-center py-16 glass-surface">
      <BlockSpinner
        :size="24"
        class="text-gray-500 dark:text-gray-500"
        aria-label="Searching this playlist"
      />
    </div>

    <div
      v-else-if="!files.length"
      class="flex flex-col items-center px-4 py-12 text-center glass-surface"
    >
      <UIcon
        name="i-lucide-search"
        class="mb-3 h-12 w-12 text-gray-400 dark:text-gray-600"
        aria-hidden="true"
      />
      <p class="font-medium text-gray-900 dark:text-gray-100">No matches in this playlist</p>
      <p class="mt-1 text-sm text-gray-600 dark:text-gray-400">
        Try another title, artist, album, or a line from the lyrics.
      </p>
    </div>

    <template v-else>
      <ul class="flex flex-col divide-y divide-gray-100/50 dark:divide-gray-800/50">
        <PlaylistSearchResultRow
          v-for="file in files"
          :key="file.fileId"
          :file="file"
          :position="positionOf(file)"
          :is-playing="isFilePlaying(file)"
          @play="emit('play', file)"
          @remove="emit('remove', file)"
        />
      </ul>

      <div
        v-if="totalPages > 1"
        class="flex justify-center border-t border-gray-200/70 px-4 py-2 glass-surface dark:border-gray-700/70"
      >
        <UPagination
          v-model:page="page"
          :total="totalCount"
          :items-per-page="PAGE_SIZE"
          :sibling-count="1"
          size="sm"
          aria-label="Search result pages"
        />
      </div>
    </template>
  </section>
</template>

<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref, watch } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { searchPlaylistItems } from "@/queries/playlist";

import PlaylistSearchResultRow from "./PlaylistSearchResultRow.vue";

const PAGE_SIZE = 50;

const { playlistId, query, playingIdentity, positions } = defineProps<{
  playlistId: string;
  query: string;
  // The playlist item now playing, or its file when it was not played from a playlist.
  playingIdentity: string | null;
  // Track numbers by playlist item id.
  positions: ReadonlyMap<string, number>;
}>();

const emit = defineEmits<{
  play: [file: MediaFileDto];
  remove: [file: MediaFileDto];
  // The page shows the count beside the search field; null while there is no answer yet.
  count: [matches: number | null];
}>();

const page = ref(1);

// Registered before the query so a new search never asks for the old page first.
watch(
  () => query,
  () => {
    page.value = 1;
  },
);

const search = useQuery(() =>
  searchPlaylistItems({ playlistId, query, page: page.value, pageSize: PAGE_SIZE }),
);

const files = computed(() => search.data.value?.items ?? []);
const totalCount = computed(() => search.data.value?.totalCount ?? 0);
const totalPages = computed(() => search.data.value?.totalPages ?? 0);

// Removing the last result of the last page leaves a page that no longer exists.
watch(
  () => search.data.value,
  (result) => {
    if (!result) return;
    page.value = Math.min(page.value, Math.max(1, result.totalPages));
  },
);

// An empty page of a search that has matches is on its way to a page that exists.
const isWaiting = computed(
  () => search.isPending.value || (!files.value.length && totalCount.value > 0),
);

watch(
  () => (search.status.value === "success" ? totalCount.value : null),
  (matches) => emit("count", matches),
  { immediate: true },
);

const positionOf = (file: MediaFileDto): number | undefined =>
  file.playlistItemId ? positions.get(file.playlistItemId) : undefined;

const isFilePlaying = (file: MediaFileDto): boolean =>
  playingIdentity !== null &&
  (file.playlistItemId === playingIdentity || file.fileId === playingIdentity);
</script>
