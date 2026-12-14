<script setup lang="ts">
import { useDebounceFn } from "@vueuse/core";
import { computed, watch } from "vue";

import { useSettingsSync } from "@/composables/useSettingsSync";
import { useSettingsStore } from "@/stores/settings";
import { formatCount } from "@/utils/count";

import SettingsChip from "./SettingsChip.vue";
import SettingsSection from "./SettingsSection.vue";

const settingsStore = useSettingsStore();
const { saveBehavior } = useSettingsSync();

const trackMinimum = (read: () => number, write: (value: number) => void) =>
  computed({
    get: read,
    set: (value: number | undefined) => {
      if (value === undefined) return;
      write(Math.round(value));
    },
  });

const autoPlaylistMinTracks = trackMinimum(
  () => settingsStore.autoPlaylistMinTracks,
  settingsStore.setAutoPlaylistMinTracks,
);
const autoPlaylistMinArtistTracks = trackMinimum(
  () => settingsStore.autoPlaylistMinArtistTracks,
  settingsStore.setAutoPlaylistMinArtistTracks,
);
const autoPlaylistMinAlbumTracks = trackMinimum(
  () => settingsStore.autoPlaylistMinAlbumTracks,
  settingsStore.setAutoPlaylistMinAlbumTracks,
);

const isOpen = computed({
  get: () => settingsStore.isAutoPlaylistsSectionOpen,
  set: (value: boolean) => settingsStore.setAutoPlaylistsSectionOpen(value),
});

// Illustrative groupings only, so the threshold effect is visible at a glance.
const sampleGroupings = [
  { count: 24, name: "Jazz" },
  { count: 12, name: "Lo-fi" },
  { count: 8, name: "Synthwave" },
  { count: 5, name: "Ambient" },
  { count: 3, name: "Field recordings" },
];

const includedSamples = computed(
  () =>
    sampleGroupings.filter((group) => group.count >= settingsStore.autoPlaylistMinTracks).length,
);

const persistAutoPlaylists = useDebounceFn(async () => {
  await saveBehavior({
    skipDeleteConfirmation: settingsStore.skipDeleteConfirmation,
    toastLevel: settingsStore.toastLevel,
    allowAutoTagRegression: settingsStore.allowAutoTagRegression,
    allowAutomaticMetadataOverwrite: settingsStore.allowAutomaticMetadataOverwrite,
    autoPlaylistMinTracks: settingsStore.autoPlaylistMinTracks,
    autoPlaylistMinArtistTracks: settingsStore.autoPlaylistMinArtistTracks,
    autoPlaylistMinAlbumTracks: settingsStore.autoPlaylistMinAlbumTracks,
  });
}, 600);

watch(
  () => [
    settingsStore.autoPlaylistMinTracks,
    settingsStore.autoPlaylistMinArtistTracks,
    settingsStore.autoPlaylistMinAlbumTracks,
  ],
  persistAutoPlaylists,
);

const handleResetAutoPlaylists = () => {
  settingsStore.resetAutoPlaylistSettings();
};
</script>

<template>
  <SettingsSection
    v-model:open="isOpen"
    icon="i-lucide-list-music"
    title="Auto-playlists"
    description="How many tracks each kind of playlist needs"
    :modified="settingsStore.isAutoPlaylistsModified"
    @reset="handleResetAutoPlaylists"
  >
    <template #summary>
      <SettingsChip
        >Artists {{ formatCount(settingsStore.autoPlaylistMinArtistTracks, "track") }}</SettingsChip
      >
      <SettingsChip
        >Albums {{ formatCount(settingsStore.autoPlaylistMinAlbumTracks, "track") }}</SettingsChip
      >
      <SettingsChip
        >Tags {{ formatCount(settingsStore.autoPlaylistMinTracks, "track") }}</SettingsChip
      >
    </template>

    <div class="space-y-6">
      <p class="text-xs text-gray-600 dark:text-gray-400 leading-relaxed">
        A grouping with fewer tracks than its minimum never becomes a playlist, and a playlist that
        drops below it is removed. Playlists you starred, renamed or edited are always kept.
      </p>

      <!-- Artist minimum -->
      <div class="flex items-start justify-between gap-4">
        <div class="flex flex-col gap-1">
          <label
            for="auto-playlist-min-artist-tracks"
            class="text-sm font-medium text-gray-900 dark:text-gray-100"
            >Artist playlists</label
          >
          <span class="text-xs text-gray-600 dark:text-gray-400 leading-relaxed">
            Tags credit every guest, so most artists have a single track.
          </span>
        </div>
        <UInputNumber
          id="auto-playlist-min-artist-tracks"
          v-model="autoPlaylistMinArtistTracks"
          :min="1"
          :max="100"
          :step="1"
          class="settings-number-input w-32 shrink-0"
        />
      </div>

      <!-- Album minimum -->
      <div class="flex items-start justify-between gap-4">
        <div class="flex flex-col gap-1">
          <label
            for="auto-playlist-min-album-tracks"
            class="text-sm font-medium text-gray-900 dark:text-gray-100"
            >Album playlists</label
          >
          <span class="text-xs text-gray-600 dark:text-gray-400 leading-relaxed">
            Badly tagged singles often carry an album title of their own.
          </span>
        </div>
        <UInputNumber
          id="auto-playlist-min-album-tracks"
          v-model="autoPlaylistMinAlbumTracks"
          :min="1"
          :max="100"
          :step="1"
          class="settings-number-input w-32 shrink-0"
        />
      </div>

      <!-- Tag and genre minimum -->
      <div class="flex items-start justify-between gap-4">
        <div class="flex flex-col gap-1">
          <label
            for="auto-playlist-min-tracks"
            class="text-sm font-medium text-gray-900 dark:text-gray-100"
            >Tag and genre playlists</label
          >
          <span class="text-xs text-gray-600 dark:text-gray-400 leading-relaxed">
            Tags and genres split into many small groupings. The samples below show which would
            become playlists.
          </span>
        </div>
        <UInputNumber
          id="auto-playlist-min-tracks"
          v-model="autoPlaylistMinTracks"
          :min="1"
          :max="100"
          :step="1"
          class="settings-number-input w-32 shrink-0"
        />
      </div>

      <div class="flex flex-wrap gap-2 -mt-3" aria-label="Sample tag and genre groupings">
        <span
          v-for="group in sampleGroupings"
          :key="group.name"
          class="inline-flex items-center gap-1.5 h-8 px-3 rounded-full border text-xs font-medium"
          :class="
            group.count >= settingsStore.autoPlaylistMinTracks
              ? 'border-primary/50 bg-primary/10 text-gray-900 dark:text-gray-100'
              : 'border-dashed border-gray-200 dark:border-gray-700 text-gray-600 dark:text-gray-400'
          "
        >
          <UIcon
            :name="
              group.count >= settingsStore.autoPlaylistMinTracks
                ? 'i-lucide-check'
                : 'i-lucide-minus'
            "
            class="w-3.5 h-3.5 shrink-0"
            :class="
              group.count >= settingsStore.autoPlaylistMinTracks
                ? 'text-green-600 dark:text-green-500'
                : ''
            "
          />
          {{ group.name }}
          <span class="font-normal text-gray-600 dark:text-gray-400">{{
            formatCount(group.count, "track")
          }}</span>
        </span>
      </div>
      <p class="text-xs text-gray-600 dark:text-gray-400 -mt-3">
        {{ includedSamples }} of {{ sampleGroupings.length }} sample groupings would become
        playlists.
      </p>

      <p class="text-xs text-gray-600 dark:text-gray-400">
        Changes apply on the next background sweep, which also removes existing playlists that fall
        below the new minimum.
      </p>
    </div>
  </SettingsSection>
</template>

<style scoped>
@media (max-width: 767px) {
  .settings-number-input :deep(input) {
    font-size: 16px;
  }
}
</style>
