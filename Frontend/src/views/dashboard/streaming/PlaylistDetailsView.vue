<template>
  <div class="px-2 md:px-6 py-5">
    <!-- Back -->
    <UButton
      icon="i-lucide-arrow-left"
      label="Playlists"
      color="neutral"
      variant="ghost"
      size="sm"
      class="mb-4 -ml-1"
      @click="router.back()"
    />

    <!-- Loading -->
    <div v-if="detailQuery.status.value === 'pending'" class="flex justify-center py-16">
      <BlockSpinner :size="24" class="text-gray-500 dark:text-gray-500" />
    </div>

    <UAlert
      v-else-if="detailQuery.status.value === 'error'"
      icon="i-lucide-circle-alert"
      color="error"
      variant="subtle"
      title="Failed to load playlist"
    />

    <template v-else-if="playlist">
      <!-- Header card with blurred cover background -->
      <div
        class="relative rounded-2xl overflow-hidden mb-6 border border-gray-200/70 dark:border-gray-700/70"
      >
        <!-- Background: blurred cover image or ambient tint -->
        <div class="absolute inset-0">
          <img
            v-if="coverUrl && !coverErrored"
            :src="coverUrl"
            :alt="playlist.name"
            class="w-full h-full object-cover blur-sm scale-125 opacity-25 dark:opacity-15"
            @error="coverErrored = true"
          />
          <div
            v-else-if="playlist.ambientTheme"
            class="w-full h-full"
            :style="{ backgroundColor: playlist.ambientTheme, opacity: 0.08 }"
          />
        </div>
        <!-- <div class="absolute inset-0 bg-white/60 dark:bg-gray-950/70" /> -->

        <!-- Content -->
        <div
          class="relative flex flex-col md:flex-row items-center md:items-end gap-6 p-5 md:p-6 frosted-glass glass-surface"
        >
          <!-- Cover image. Only a user-set cover is clickable; the generated
               PlaylistCover fallback is not artwork worth enlarging. -->
          <div
            class="w-48 shrink-0 aspect-square rounded-xl overflow-hidden shadow-lg"
            :style="coverShadowStyle"
          >
            <button
              v-if="hasExplicitCover"
              type="button"
              class="group relative block w-full h-full cursor-zoom-in"
              :aria-label="`View full-size cover for ${playlist.name}`"
              @click="isCoverModalOpen = true"
            >
              <img
                :src="coverUrl ?? undefined"
                :alt="playlist.name"
                class="w-full h-full object-cover"
                @error="coverErrored = true"
              />
              <div class="absolute inset-0 bg-black/0 transition-colors group-hover:bg-black/20" />
            </button>
            <div v-else class="w-full h-full">
              <PlaylistCover :playlist="playlist" />
            </div>
          </div>

          <!-- Info + actions -->
          <div class="flex-1 min-w-0 w-full text-center md:text-left">
            <h1 class="text-2xl md:text-3xl font-bold text-gray-900 dark:text-gray-100">
              {{ playlist.name }}
            </h1>
            <p
              v-if="playlist.description"
              class="mt-1 max-w-xl mx-auto md:mx-0 text-sm text-gray-600 dark:text-gray-400"
            >
              {{ playlist.description }}
            </p>

            <!-- Meta: count and now playing state -->
            <div
              class="flex flex-wrap items-center justify-center md:justify-start gap-x-4 gap-y-2 mt-2 text-sm text-gray-500 dark:text-gray-500"
            >
              <span>{{ itemCountLabel }}</span>
              <span
                v-if="isCurrentPlaylist"
                class="inline-flex items-center gap-1 font-medium text-gray-600 dark:text-gray-400"
              >
                <UIcon name="i-lucide-volume-2" class="w-3.5 h-3.5 text-primary" />
                Now playing
              </span>
            </div>

            <!-- Actions: one primary, one utility, one overflow menu -->
            <div class="flex items-center justify-center md:justify-start gap-2 mt-4">
              <UTooltip :text="playButtonLabel">
                <UButton
                  :icon="playButtonIcon"
                  color="primary"
                  variant="solid"
                  square
                  :aria-label="playButtonLabel"
                  class="size-14 rounded-full justify-center shadow-lg transition-transform hover:scale-105"
                  :ui="{ leadingIcon: isLoadingQueue ? 'size-6' : 'size-6 icon-solid' }"
                  :loading="isLoadingQueue"
                  :disabled="!hasPlayableItems && !isPlaylistPlaying"
                  @click="handlePlay"
                />
              </UTooltip>

              <UTooltip v-if="!isMobile" text="Shuffle">
                <UButton
                  icon="i-lucide-shuffle"
                  color="neutral"
                  variant="ghost"
                  square
                  aria-label="Shuffle"
                  class="size-10 rounded-full justify-center"
                  :disabled="!hasPlayableItems || isLoadingQueue"
                  @click="shuffleAll"
                />
              </UTooltip>

              <UTooltip v-if="!isMobile" :text="favoriteActionLabel">
                <PlaylistFavoriteButton
                  variant="inline"
                  :playlist="playlist"
                  :disabled="isFavoritePending"
                  @favorite="toggleFavorite"
                />
              </UTooltip>

              <UDropdownMenu :items="menuItems" :content="{ align: 'start' }">
                <UButton
                  icon="i-lucide-ellipsis"
                  color="neutral"
                  variant="ghost"
                  square
                  aria-label="More actions"
                  class="size-10 rounded-full justify-center"
                />
              </UDropdownMenu>
            </div>
          </div>
        </div>
      </div>

      <!-- Empty state -->
      <div
        v-if="!localItems.length && !showAddTracks"
        class="flex flex-col items-center justify-center py-16 text-center border border-dashed border-gray-200/70 dark:border-gray-700/70 rounded-xl"
      >
        <UIcon
          name="i-mdi-music-note-off"
          class="w-12 h-12 text-gray-400 dark:text-gray-600 mb-3"
        />
        <p class="font-medium text-gray-900 dark:text-gray-100">No items in this playlist</p>
        <p class="text-sm text-gray-600 dark:text-gray-400 mt-1 mb-4">
          Add tracks from your library to start listening.
        </p>
        <UButton
          icon="i-lucide-plus"
          label="Add tracks"
          color="primary"
          variant="solid"
          size="sm"
          @click="toggleAddTracks"
        />
      </div>

      <!-- Item list with ambient color tint -->
      <section
        v-else
        aria-label="Items"
        class="relative rounded-xl overflow-hidden border border-gray-200/70 dark:border-gray-700/70"
      >
        <!-- Ambient color background overlay -->
        <div
          v-if="playlist.ambientTheme"
          class="absolute inset-0 pointer-events-none"
          :style="{ backgroundColor: playlist.ambientTheme, opacity: ambientListOpacity }"
        />
        <!-- Ambient top accent line -->
        <div
          v-if="playlist.ambientTheme"
          class="absolute top-0 inset-x-0 h-0.5 pointer-events-none z-10"
          :style="{ backgroundColor: playlist.ambientTheme, opacity: 0.4 }"
        />

        <div class="relative divide-y divide-gray-200/70 dark:divide-gray-700/70">
          <!-- The search field has no box of its own: this row is the field, and its
               bottom border carries the focus state. -->
          <div
            class="flex h-12 items-center gap-1 pr-2 transition-colors frosted-glass glass-surface-strong has-[input:focus]:border-primary"
          >
            <h2
              v-if="showAddTracks"
              class="min-w-0 flex-1 truncate px-4 text-sm font-semibold text-gray-900 dark:text-gray-100"
            >
              Add tracks
            </h2>

            <template v-else>
              <UInput
                ref="itemSearchInput"
                v-model="itemSearchTerm"
                icon="i-lucide-search"
                placeholder="Search in this playlist"
                aria-label="Search in this playlist"
                :maxlength="PLAYLIST_SEARCH_MAX_LENGTH"
                variant="none"
                class="min-w-0 flex-1"
                :ui="itemSearchUi"
                @keydown.esc="onItemSearchEscape"
              />
              <span
                role="status"
                class="shrink-0 text-xs tabular-nums text-gray-600 dark:text-gray-400"
              >
                {{ matchCountLabel }}
              </span>
              <UButton
                v-if="itemSearchTerm"
                icon="i-lucide-x"
                color="neutral"
                variant="ghost"
                size="sm"
                square
                class="shrink-0 justify-center"
                aria-label="Clear search"
                @click="clearAndFocusItemSearch"
              />
            </template>

            <span
              aria-hidden="true"
              class="mx-1 h-6 w-px shrink-0 bg-gray-200/70 dark:bg-gray-700/70"
            />
            <UButton
              :icon="addTracksIcon"
              :label="addTracksLabel"
              color="neutral"
              variant="ghost"
              size="sm"
              :ui="{ label: 'max-sm:sr-only' }"
              class="shrink-0 max-sm:w-9 max-sm:justify-center max-sm:px-0"
              @click="toggleAddTracks"
            />
          </div>

          <div v-if="showAddTracks" class="p-4 glass-surface">
            <PlaylistTrackSearch
              :adding-ids="addingIds"
              :added-ids="addedItemJobIds"
              @add="handleAddItem"
            />
          </div>

          <PlaylistSearchResults
            v-if="itemSearchQuery"
            :playlist-id="playlistId"
            :query="itemSearchQuery"
            :playing-identity="playingIdentity"
            :positions="itemPositions"
            @play="playSearchResult"
            @remove="confirmRemoveSearchResult"
            @count="matchCount = $event"
          />

          <div
            v-else-if="localItems.length"
            class="flex flex-col divide-y divide-gray-100/50 dark:divide-gray-800/50"
          >
            <PlaylistItemRow
              v-for="item in localItems"
              :key="item.id"
              :item="item"
              :dragged-item-id="draggedItemId"
              :is-playing="isItemPlaying(item)"
              @remove="confirmRemoveItem(item.id, item.title ?? item.fileName)"
              @drag-start="onDragStart"
              @drag-end="onDragEnd"
              @drag-over="onDragOver"
              @drop="onDrop"
              @play="playFromItem(item.id, item.fileId)"
            />
          </div>
        </div>
      </section>

      <!-- Reorder saving indicator -->
      <p
        v-if="isReorderingPlaylistItem"
        class="text-xs text-gray-500 dark:text-gray-500 text-center mt-2"
      >
        Saving order...
      </p>
    </template>
  </div>

  <!-- Full-size cover overlay. Deliberate exception to the shared modalUi preset:
       sizes itself to the artwork (w-max) instead of a fixed preset width.
       Still solid, no glass classes. Only mounted for an explicit user cover. -->
  <UModal
    v-if="playlist && hasExplicitCover"
    v-model:open="isCoverModalOpen"
    :title="playlist.name"
    :description="playlist.description ?? undefined"
    :ui="{ content: 'w-max max-w-[calc(100vw-2rem)] sm:max-w-[calc(100vw-4rem)]' }"
  >
    <template #content="{ close }">
      <div class="overflow-hidden rounded-lg">
        <div class="relative">
          <img
            :src="coverUrl ?? undefined"
            :alt="playlist.name"
            class="block max-h-[75dvh] w-auto max-w-full"
          />

          <UButton
            icon="i-lucide-x"
            color="neutral"
            variant="solid"
            size="sm"
            square
            aria-label="Close"
            class="absolute top-3 right-3 justify-center rounded-full bg-black/60 text-white hover:bg-black/80"
            @click="close"
          />
        </div>

        <!-- w-0 min-w-full: the caption matches the image width instead of widening the modal -->
        <div class="w-0 min-w-full px-4 py-3">
          <p class="m-0 truncate text-sm font-semibold text-gray-900 dark:text-gray-100">
            {{ playlist.name }}
          </p>
          <p
            v-if="playlist.description"
            class="m-0 truncate text-sm text-gray-600 dark:text-gray-400"
          >
            {{ playlist.description }}
          </p>
        </div>
      </div>
    </template>
  </UModal>

  <!-- Edit modal -->
  <UModal
    v-model:open="showEditModal"
    title="Edit playlist"
    description="Update the details and artwork for your collection."
    :ui="playlistModalUi"
  >
    <template #body>
      <PlaylistForm
        v-if="playlist"
        :initial="playlist as any"
        :loading="isUpdating"
        @submit="handleUpdate"
        @cancel="showEditModal = false"
      />
    </template>
  </UModal>

  <!-- Delete confirm modal -->
  <UModal
    v-model:open="showDeleteModal"
    title="Delete Playlist"
    :ui="{ content: glassModalContent }"
  >
    <template #body>
      <p class="text-sm text-default">
        Are you sure you want to delete
        <span class="font-semibold">{{ playlist?.name }}</span>? This cannot be undone.
      </p>
    </template>
    <template #footer>
      <div class="flex justify-end gap-2">
        <UButton
          label="Cancel"
          color="neutral"
          variant="outline"
          @click="showDeleteModal = false"
        />
        <UButton
          label="Delete"
          color="error"
          variant="solid"
          :loading="isDeletingPlaylist"
          @click="handleDelete"
        />
      </div>
    </template>
  </UModal>

  <!-- Remove item confirm modal -->
  <UModal
    v-model:open="showRemoveItemModal"
    title="Remove Item"
    :ui="{ content: glassModalContent }"
  >
    <template #body>
      <p class="text-sm text-default">Remove this item from the playlist?</p>
    </template>
    <template #footer>
      <div class="flex justify-end gap-2">
        <UButton
          label="Cancel"
          color="neutral"
          variant="outline"
          @click="showRemoveItemModal = false"
        />
        <UButton
          label="Remove"
          color="error"
          variant="solid"
          :loading="isRemovingPlaylistItem"
          @click="handleRemoveItem"
        />
      </div>
    </template>
  </UModal>
</template>

<script setup lang="ts">
import type { DropdownMenuItem } from "@nuxt/ui";

import { useQuery, useQueryCache } from "@pinia/colada";
import { breakpointsTailwind, useBreakpoints, useDebounceFn } from "@vueuse/core";
import { computed, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";

import type { MediaFileDto } from "@/api/streaming";
import type { UpdatePlaylistSchema } from "@/schemas/playlist";

import { httpStatus } from "@/api/errors";
import { type PlaylistItemResponse, playlistApi } from "@/api/playlist";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import PlaylistCover from "@/components/streaming/playlist/PlaylistCover.vue";
import PlaylistFavoriteButton from "@/components/streaming/playlist/PlaylistFavoriteButton.vue";
import PlaylistForm from "@/components/streaming/playlist/PlaylistForm.vue";
import PlaylistItemRow from "@/components/streaming/playlist/PlaylistItemRow.vue";
import PlaylistSearchResults from "@/components/streaming/playlist/PlaylistSearchResults.vue";
import PlaylistTrackSearch from "@/components/streaming/playlist/PlaylistTrackSearch.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useTheme } from "@/composables/useTheme";
import { findPlaylistItemIndex, loadPlaylistAnchorPage } from "@/features/player/source";
import { PLAYLIST_SEARCH_MAX_LENGTH } from "@/features/playlists/display";
import { quoted } from "@/features/toast/format";
import {
  addPlaylistItem,
  deletePlaylist,
  removePlaylistItem,
  reorderPlaylistItems,
  setPlaylistFavorite,
  updatePlaylist,
} from "@/mutations/playlists";
import { PLAYLIST_QUERY_KEYS } from "@/queries/playlist";
import { usePlayerStore } from "@/stores/stream-player";
import { formatCount } from "@/utils/count";
import { glassModalContent, playlistModalUi } from "@/utils/modal-ui";

const store = usePlayerStore();
const queryCache = useQueryCache();
const toast = useAppToast("playlists");

const playlistLabel = () => (playlist.value?.name ? quoted(playlist.value.name) : "this playlist");
const { isDark } = useTheme();

// Below md the header keeps only the play button and the overflow menu.
const isMobile = useBreakpoints(breakpointsTailwind).smaller("md");

const isLoadingQueue = ref(false);
const isAddingAllToQueue = ref(false);

const addAllToQueue = async () => {
  if (isAddingAllToQueue.value) return;
  isAddingAllToQueue.value = true;
  try {
    const total = await store.addPlaylistToQueue(playlistId.value, playlist.value?.name ?? null);
    if (total === 0) {
      toast.warning(`${playlistLabel()} has no tracks yet`, "Add some tracks before queueing it.");
      return;
    }
    toast.success(`Added ${formatCount(total, "track")} to the queue`, {
      description: `From ${playlistLabel()}`,
      source: "playback",
    });
  } catch (err) {
    toast.error(`Couldn't queue ${playlistLabel()}`, err, { retry: addAllToQueue });
  } finally {
    isAddingAllToQueue.value = false;
  }
};

const playAll = async () => {
  isLoadingQueue.value = true;
  try {
    await store.startContext(
      { isVideo: false, playlistId: playlistId.value },
      { label: playlist.value?.name ?? "Playlist" },
    );
  } catch (err) {
    toast.error(`Couldn't play ${playlistLabel()}`, err, { retry: playAll, source: "playback" });
  } finally {
    isLoadingQueue.value = false;
  }
};

const shuffleAll = async () => {
  isLoadingQueue.value = true;
  try {
    await store.startContext(
      { isVideo: false, playlistId: playlistId.value },
      { label: playlist.value?.name ?? "Playlist", shuffle: true },
    );
  } catch (err) {
    toast.error(`Couldn't shuffle ${playlistLabel()}`, err, {
      retry: shuffleAll,
      source: "playback",
    });
  } finally {
    isLoadingQueue.value = false;
  }
};

const route = useRoute();
const router = useRouter();

const playlistId = computed(() => route.params.id as string);

// The playlist this view shows is the player's source while its context
// points at it, so the header keeps a playing state after loading finishes.
const isCurrentPlaylist = computed(() => store.context?.ref.playlistId === playlistId.value);

const isPlaylistPlaying = computed(() => isCurrentPlaylist.value && store.isPlaying);

const playButtonIcon = computed(() =>
  isPlaylistPlaying.value ? "i-lucide-pause" : "i-lucide-play",
);

const playButtonLabel = computed(() => {
  if (!isCurrentPlaylist.value) return "Play all";
  return store.isPlaying ? "Pause" : "Resume";
});

const handlePlay = () => {
  if (isCurrentPlaylist.value) {
    store.togglePlay();
    return;
  }
  void playAll();
};

// Identity of the now-playing file: the playlist occurrence when it has one,
// otherwise the file itself. Matched against row ids so the row the audio is
// coming from stays highlighted even when queued rather than context-played.
const playingIdentity = computed(() => {
  const file = store.nowPlaying?.file ?? null;
  if (!file) return null;
  return file.playlistItemId ?? file.fileId;
});

const isItemPlaying = (item: PlaylistItemResponse): boolean => {
  const identity = playingIdentity.value;
  if (!identity) return false;
  return item.id === identity || item.fileId === identity;
};

const detailQuery = useQuery({
  key: () => PLAYLIST_QUERY_KEYS.detail(playlistId.value),
  query: () => playlistApi.getById(playlistId.value),
  staleTime: 30_000,
});

const playlist = computed(() => detailQuery.data.value ?? null);

const coverUrl = computed(() =>
  playlist.value?.hasCover
    ? playlistApi.getPlaylistCoverUrl(playlistId.value, playlist.value.updatedAt)
    : null,
);
const coverErrored = ref(false);

// A fresh upload bumps updatedAt (new ?v= cache-buster), so drop any latched
// error then instead of hiding a cover that exists now.
watch(
  () => [playlistId.value, playlist.value?.updatedAt],
  () => {
    coverErrored.value = false;
  },
);

// True only when the user set a cover and it loaded. The generated
// PlaylistCover fallback is not artwork worth enlarging.
const hasExplicitCover = computed(() => coverUrl.value !== null && !coverErrored.value);

const isCoverModalOpen = ref(false);

// Close the viewer if the cover disappears (error, or replaced by a failed upload).
watch(hasExplicitCover, (hasCover) => {
  if (!hasCover) isCoverModalOpen.value = false;
});

// Ambient color helpers
const coverShadowStyle = computed(() => {
  if (!playlist.value?.ambientTheme) return {};
  return {
    boxShadow: `0 8px 24px -4px color-mix(in srgb, ${playlist.value.ambientTheme} 30%, transparent)`,
  };
});

const ambientListOpacity = computed(() => (isDark.value ? 0.1 : 0.06));

const { mutateAsync: update, isLoading: isUpdating, state: updateState } = updatePlaylist();
const { mutateAsync: remove, isLoading: isDeletingPlaylist, state: deleteState } = deletePlaylist();
const { mutateAsync: addItem } = addPlaylistItem();
const {
  mutateAsync: removeItem,
  isLoading: isRemovingPlaylistItem,
  state: removeItemState,
} = removePlaylistItem();
const {
  mutateAsync: reorder,
  isLoading: isReorderingPlaylistItem,
  state: reorderState,
} = reorderPlaylistItems();
const { mutateAsync: setFavorite, isLoading: isFavoritePending } = setPlaylistFavorite();

const toggleFavorite = async () => {
  const target = playlist.value;
  if (!target || isFavoritePending.value) return;

  try {
    await setFavorite({ playlistId: target.id, isStarred: !target.isStarred });
  } catch (err) {
    toast.error(`Couldn't update favorites for ${playlistLabel()}`, err);
  }
};

// Local item list
const localItems = ref<PlaylistItemResponse[]>([]);

watch(
  () => playlist.value?.items,
  (items) => {
    if (items) localItems.value = [...items];
  },
  { immediate: true },
);

const hasPlayableItems = computed(() => localItems.value.some((item) => !item.isInTrash));

// The search runs on the server, so it keeps finding every track even if this
// page stops loading the whole playlist at once.
const itemSearchTerm = ref("");
const itemSearchQuery = ref("");

const setItemSearchQuery = useDebounceFn((term: string) => {
  itemSearchQuery.value = term.trim();
}, 250);

watch(itemSearchTerm, (term) => setItemSearchQuery(term));

const clearItemSearch = () => {
  itemSearchTerm.value = "";
  itemSearchQuery.value = "";
};

watch(playlistId, clearItemSearch);

const itemSearchInput = ref<{ inputRef: HTMLInputElement | null } | null>(null);

// Lines the icon and the text up with the grip and number columns of the rows below.
const itemSearchUi = { base: "h-12 ps-11 pe-2", leading: "ps-4", leadingIcon: "size-4" };

const clearAndFocusItemSearch = () => {
  clearItemSearch();
  itemSearchInput.value?.inputRef?.focus();
};

// Only an Escape that has something to clear is ours; otherwise the player and
// other page-wide handlers get it.
const onItemSearchEscape = (event: KeyboardEvent) => {
  if (!itemSearchTerm.value) return;
  event.stopPropagation();
  clearItemSearch();
};

// Null until the current search has an answer.
const matchCount = ref<number | null>(null);

const matchCountLabel = computed(() => {
  if (!itemSearchQuery.value || matchCount.value === null) return "";
  return formatCount(matchCount.value, "match", "matches");
});

const itemPositions = computed(
  () => new Map(localItems.value.map((item) => [item.id, item.position + 1])),
);

const addedItemJobIds = computed(() => new Set(localItems.value.map((i) => i.transpilationJobId)));

const addingIds = ref<Set<string>>(new Set());

// Modal state
const showAddTracks = ref(false);
const showEditModal = ref(false);
const showDeleteModal = ref(false);
const showRemoveItemModal = ref(false);
const removeItemTarget = ref<{ itemId: string; name: string } | null>(null);

// Header display helpers
const itemCountLabel = computed(() => formatCount(localItems.value.length, "item"));

const addTracksIcon = computed(() => (showAddTracks.value ? "i-lucide-check" : "i-lucide-plus"));
const addTracksLabel = computed(() => (showAddTracks.value ? "Done" : "Add tracks"));

// Adding replaces the playlist search, so the list below shows every track,
// including the ones just added.
const toggleAddTracks = () => {
  showAddTracks.value = !showAddTracks.value;
  clearItemSearch();
};

const favoriteActionLabel = computed(() =>
  playlist.value?.isStarred ? "Remove from favorites" : "Add to favorites",
);
const favoriteIcon = computed(() =>
  playlist.value?.isStarred ? "i-lucide-heart-off" : "i-lucide-heart",
);

// Overflow menu: secondary actions first, destructive action in its own group.
// Shuffle only lives here on mobile, where the header shows a single action.
const menuItems = computed<DropdownMenuItem[][]>(() => {
  const hasNothingToPlay = !hasPlayableItems.value;
  const secondary: DropdownMenuItem[] = [];

  if (isMobile.value) {
    secondary.push(
      {
        label: "Shuffle",
        icon: "i-lucide-shuffle",
        disabled: hasNothingToPlay || isLoadingQueue.value,
        onSelect: shuffleAll,
      },
      {
        label: favoriteActionLabel.value,
        icon: favoriteIcon.value,
        disabled: isFavoritePending.value,
        onSelect: toggleFavorite,
      },
    );
  }

  secondary.push(
    {
      label: "Add all to queue",
      icon: "i-lucide-list-plus",
      disabled: hasNothingToPlay || isAddingAllToQueue.value,
      onSelect: addAllToQueue,
    },
    {
      label: "Edit playlist",
      icon: "i-lucide-pencil",
      onSelect: () => {
        showEditModal.value = true;
      },
    },
  );

  const destructive: DropdownMenuItem[] = [
    {
      label: "Delete playlist",
      icon: "i-lucide-trash-2",
      color: "error",
      onSelect: () => {
        showDeleteModal.value = true;
      },
    },
  ];

  return [secondary, destructive];
});

// Drag-and-drop state
const draggedItemId = ref<string | null>(null);

// The server only says that a track can't be played, so the refreshed playlist tells why.
const explainUnplayableTrack = async (itemId: string) => {
  try {
    // An open search in this playlist is stored under the same key, so it refreshes too.
    await queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.detail(playlistId.value) });
  } catch (err) {
    toast.error(`Couldn't refresh ${playlistLabel()}`, err);
    return;
  }

  const item = playlist.value?.items.find((candidate) => candidate.id === itemId);

  if (!item) {
    toast.warning("That track is no longer in this playlist");
    return;
  }

  if (item.isInTrash) {
    toast.warning("That track is in the trash", "Restore the file to play it.");
    return;
  }

  toast.warning(
    "That track can't be played right now",
    "It may still be transcoding, or the version it uses was deleted.",
  );
};

const playFromItem = async (itemId: string, fileId: string) => {
  isLoadingQueue.value = true;
  const descriptor = { isVideo: false, playlistId: playlistId.value };
  try {
    const result = await loadPlaylistAnchorPage(playlistId.value, fileId, itemId);
    const index = findPlaylistItemIndex(result.items, itemId);
    if (index === -1) {
      toast.warning("That track is no longer in this playlist", "The list refreshes to match.");
      return;
    }
    const file = result.items[index];
    if (!file) {
      toast.warning("That track is no longer in this playlist", "The list refreshes to match.");
      return;
    }
    await store.playTrackInContext(file, descriptor, playlist.value?.name ?? "Playlist");
  } catch (err) {
    // The open list can be out of date, for example after the file was deleted in another tab.
    if (httpStatus(err) === 404) {
      await explainUnplayableTrack(itemId);
      return;
    }

    toast.error(`Couldn't start playback from ${playlistLabel()}`, err, {
      retry: () => playFromItem(itemId, fileId),
      source: "playback",
    });
  } finally {
    isLoadingQueue.value = false;
  }
};

const playSearchResult = (file: MediaFileDto) => {
  if (file.playlistItemId) void playFromItem(file.playlistItemId, file.fileId);
};

const onDragStart = (id: string) => {
  draggedItemId.value = id;
};

const onDragEnd = () => {
  draggedItemId.value = null;
};

const onDragOver = (targetId: string) => {
  if (!draggedItemId.value || draggedItemId.value === targetId) return;

  const items = [...localItems.value];
  const fromIndex = items.findIndex((i) => i.id === draggedItemId.value);
  const toIndex = items.findIndex((i) => i.id === targetId);
  if (fromIndex === -1 || toIndex === -1) return;

  const [moved] = items.splice(fromIndex, 1);
  items.splice(toIndex, 0, moved);
  localItems.value = items;
};

const onDrop = async (targetId: string) => {
  draggedItemId.value = null;

  try {
    await reorder({
      playlistId: playlistId.value,
      req: { orderedItemIds: localItems.value.map((i) => i.id) },
    });
  } catch (err) {
    toast.error(`Couldn't save the new order of ${playlistLabel()}`, err, {
      retry: () => onDrop(targetId),
    });
  }
};

const handleAddItem = async (transpilationJobId: string) => {
  addingIds.value = new Set([...addingIds.value, transpilationJobId]);
  try {
    await addItem({ playlistId: playlistId.value, req: { transpilationJobId } });
  } catch (err) {
    toast.error(`Couldn't add the track to ${playlistLabel()}`, err, {
      retry: () => handleAddItem(transpilationJobId),
    });
  } finally {
    addingIds.value = new Set([...addingIds.value].filter((id) => id !== transpilationJobId));
  }
};

const confirmRemoveItem = (itemId: string, name: string) => {
  removeItemTarget.value = { itemId, name };
  showRemoveItemModal.value = true;
};

const confirmRemoveSearchResult = (file: MediaFileDto) => {
  if (file.playlistItemId) confirmRemoveItem(file.playlistItemId, file.title ?? file.fileName);
};

const handleUpdate = async (payload: UpdatePlaylistSchema) => {
  try {
    // Upload the bytes before flagging the cover: the update bumps updatedAt
    // (new ?v= cache-buster), and a cover URL fetched before the upload lands
    // reads a 404 that nginx then caches.
    if (payload.coverFile) {
      await playlistApi.uploadPlaylistCover(playlistId.value, payload.coverFile);
    }
    await update({
      id: playlistId.value,
      req: {
        name: payload.name,
        description: payload.description,
        // Sending false would remove the cover the playlist already has.
        hasCover: payload.coverFile ? true : undefined,
      },
    });
    if (!updateState.value.error) {
      showEditModal.value = false;
      toast.success(`Saved changes to ${quoted(payload.name)}`);
    }
  } catch (err) {
    toast.error(`Couldn't save changes to ${quoted(payload.name)}`, err);
  }
};

const handleDelete = async () => {
  const name = playlistLabel();

  try {
    await remove(playlistId.value);
  } catch (err) {
    toast.error(`Couldn't delete ${name}`, err);
    return;
  }

  if (!deleteState.value.error) {
    toast.success(`Deleted ${name}`);
    router.push("/streaming/playlists");
  }
};

const handleRemoveItem = async () => {
  if (!removeItemTarget.value) return;

  const { itemId, name } = removeItemTarget.value;
  const trackLabel = quoted(name);

  try {
    await removeItem({ playlistId: playlistId.value, itemId });
  } catch (err) {
    toast.error(`Couldn't remove ${trackLabel} from ${playlistLabel()}`, err);
    return;
  }

  if (!removeItemState.value.error) {
    showRemoveItemModal.value = false;
    removeItemTarget.value = null;
    toast.success(`Removed ${trackLabel} from ${playlistLabel()}`);
  }
};
</script>
