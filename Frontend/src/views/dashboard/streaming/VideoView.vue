<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { useLocalStorage, useMediaQuery } from "@vueuse/core";
import { storeToRefs } from "pinia";
import { computed, onMounted, onUnmounted, ref, watch } from "vue";

import type { MediaFileDto } from "@/api/streaming";
import type { UpNextItem } from "@/stores/player/types";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import MediaGrid from "@/components/streaming/library/MediaGrid.vue";
import VideoPlayerSkin from "@/components/streaming/player/VideoPlayerSkin.vue";
import VideoContinueShelf from "@/components/streaming/video/VideoContinueShelf.vue";
import VideoEmptyHero from "@/components/streaming/video/VideoEmptyHero.vue";
import VideoEmptyRail from "@/components/streaming/video/VideoEmptyRail.vue";
import VideoHero from "@/components/streaming/video/VideoHero.vue";
import VideoNowPlayingCard from "@/components/streaming/video/VideoNowPlayingCard.vue";
import VideoUpNext from "@/components/streaming/video/VideoUpNext.vue";
import { useVideoHistory } from "@/composables/useVideoHistory";
import { VIDEO_LIBRARY_LABEL, VIDEO_LIBRARY_REF } from "@/features/player/source";
import { type VideoResumeCandidate, resumeCandidates } from "@/features/player/video-resume";
import { getFilesForStreaming } from "@/queries/streaming";
import { usePlayerStore } from "@/stores/stream-player";

const HERO_CANDIDATE_LIMIT = 6;
const SHELF_CANDIDATE_LIMIT = 8;

const store = usePlayerStore();
const { activeFile, isPlaying, upNextItems, context } = storeToRefs(store);

const skinRef = ref<InstanceType<typeof VideoPlayerSkin> | null>(null);

const theatre = useLocalStorage("video-theatre-mode", false);

// Theatre only changes anything while the up-next list sits beside the player.
const isWide = useMediaQuery("(min-width: 1280px)");
const theatreActive = computed(() => theatre.value && isWide.value);

const toggleTheatre = () => {
  theatre.value = !theatre.value;
};

const { data: libraryPreview, isPending: libraryPending } = useQuery(() =>
  getFilesForStreaming({ page: 1, pageSize: 20, isVideo: true, query: null }),
);

const { recentEntries } = useVideoHistory();

const hasActiveVideo = computed(() => activeFile.value?.isVideo ?? false);

const libraryItems = computed<MediaFileDto[]>(() => libraryPreview.value?.items ?? []);
const libraryTotal = computed(() => libraryPreview.value?.totalCount ?? 0);

const libraryEmpty = computed(
  () => !libraryPending.value && libraryTotal.value === 0 && !hasActiveVideo.value,
);

const resumable = computed(() =>
  resumeCandidates(recentEntries.value, libraryItems.value, SHELF_CANDIDATE_LIMIT),
);

// With nothing unfinished the hero falls back to the newest video in the library.
const heroCandidates = computed<VideoResumeCandidate[]>(() => {
  if (hasActiveVideo.value) return [];

  const unfinished = resumable.value.slice(0, HERO_CANDIDATE_LIMIT);
  if (unfinished.length > 0) return unfinished;

  const first = libraryItems.value[0];
  if (!first) return [];
  return [{ file: first, positionSeconds: null }];
});

const shelfCandidates = computed(() =>
  resumable.value.filter((candidate) => candidate.file.fileId !== activeFile.value?.fileId),
);

const videoEntries = computed<UpNextItem[]>(() =>
  upNextItems.value.filter((item) => item.file.isVideo && item.kind !== "history"),
);

const contextLabel = computed(() => context.value?.label ?? VIDEO_LIBRARY_LABEL);

const restartFileId = ref<string | null>(null);

const playInLibrary = (file: MediaFileDto) => {
  void store.playTrackInContext(file, VIDEO_LIBRARY_REF, VIDEO_LIBRARY_LABEL);
  window.scrollTo({ top: 0, behavior: "smooth" });
};

const restartInLibrary = (file: MediaFileDto) => {
  restartFileId.value = file.fileId;
  playInLibrary(file);
};

const clearRestart = () => {
  restartFileId.value = null;
};

// A video that starts without a saved spot never asks the skin, so playback itself clears the flag.
watch(isPlaying, (playing) => {
  if (playing) clearRestart();
});

const isTypingTarget = (target: EventTarget | null) => {
  const element = target as HTMLElement | null;
  const tag = element?.tagName ?? "";
  const isField = tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT";
  return isField || Boolean(element?.isContentEditable);
};

const SHORTCUTS: Record<string, () => void> = {
  " ": () => store.togglePlay(),
  ArrowLeft: () => skinRef.value?.seekBy(-10),
  ArrowRight: () => skinRef.value?.seekBy(10),
  f: () => skinRef.value?.toggleFullscreen(),
  m: () => skinRef.value?.toggleMute(),
  n: () => void store.next(),
  t: () => toggleTheatre(),
};

const onKeydown = (event: KeyboardEvent) => {
  if (!hasActiveVideo.value) return;
  if (event.ctrlKey || event.metaKey || event.altKey) return;
  if (isTypingTarget(event.target)) return;

  const action = SHORTCUTS[event.key] ?? SHORTCUTS[event.key.toLowerCase()];
  if (!action) return;

  // Buttons and sliders keep their own Space and arrow behaviour.
  const tag = (event.target as HTMLElement | null)?.tagName ?? "";
  const ownsKey = tag === "BUTTON" && event.key === " ";
  if (ownsKey) return;

  event.preventDefault();
  action();
};

onMounted(() => {
  document.addEventListener("keydown", onKeydown);
});

onUnmounted(() => {
  document.removeEventListener("keydown", onKeydown);
});
</script>

<template>
  <div class="flex min-h-full w-full flex-col gap-4 p-3">
    <header
      class="flex shrink-0 items-center gap-2.5 rounded-xl border border-gray-200/70 px-4 py-3 frosted-glass glass-surface-strong md:px-5 dark:border-gray-700/70"
    >
      <UIcon name="i-lucide-video" class="h-5 w-5 shrink-0 text-gray-600 dark:text-gray-400" />
      <h1 class="truncate text-xl font-semibold text-gray-900 dark:text-gray-100">Videos</h1>
      <UBadge v-if="!libraryPending" color="neutral" variant="subtle" size="sm">
        {{ libraryTotal }}
      </UBadge>
    </header>

    <div v-if="libraryEmpty" class="grid gap-4 xl:grid-cols-[minmax(0,1fr)_360px]">
      <div class="video-stage-frame">
        <VideoEmptyHero />
      </div>
      <VideoEmptyRail />
    </div>

    <div v-else class="video-layout" :class="{ 'video-layout-theatre': theatreActive }">
      <section aria-label="Video player" class="video-area-player">
        <div
          v-if="libraryPending && !hasActiveVideo"
          class="video-stage-frame flex items-center justify-center"
          role="status"
          aria-label="Loading videos"
        >
          <BlockSpinner :size="32" class="text-gray-400" />
        </div>

        <div v-else-if="heroCandidates.length > 0" class="video-stage-frame">
          <VideoHero
            :candidates="heroCandidates"
            @resume="playInLibrary"
            @restart="restartInLibrary"
          />
        </div>

        <VideoPlayerSkin
          v-else
          ref="skinRef"
          :theatre="theatreActive"
          :can-theatre="isWide"
          :restart-file-id="restartFileId"
          @toggle-theatre="toggleTheatre"
          @restart-handled="clearRestart"
        />
      </section>

      <VideoNowPlayingCard
        v-if="hasActiveVideo && activeFile"
        class="video-area-info"
        :file="activeFile"
      />

      <aside
        class="video-area-rail overflow-hidden rounded-xl border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
        aria-label="Up next"
      >
        <div class="video-rail-inner">
          <VideoUpNext
            :entries="videoEntries"
            :has-active-video="hasActiveVideo"
            :suggested="libraryItems"
            :context-label="contextLabel"
            @select="playInLibrary"
          />
        </div>
      </aside>
    </div>

    <VideoContinueShelf
      v-if="hasActiveVideo && shelfCandidates.length > 0"
      :candidates="shelfCandidates"
      @select="playInLibrary"
    />

    <!-- The grid brings its own page padding, which would indent it next to the cards above. -->
    <MediaGrid
      class="-m-3"
      mediaType="video"
      :empty-message="!libraryEmpty"
      :class="{ 'flex-1': libraryEmpty }"
    />
  </div>
</template>

<style scoped>
.video-stage-frame {
  position: relative;
  width: 100%;
  aspect-ratio: 16 / 9;
  max-height: 70vh;
  min-height: 20rem;
  border-radius: 0.75rem;
  overflow: hidden;
  background: #111113;
  border: 1px solid rgba(128, 128, 128, 0.25);
}

.video-layout {
  display: grid;
  gap: 1rem;
  grid-template-columns: minmax(0, 1fr);
}

.video-area-player,
.video-area-info,
.video-area-rail {
  min-width: 0;
}

.video-rail-inner {
  max-height: 32rem;
  display: flex;
  flex-direction: column;
}

/* Theatre keeps the stacked layout: beside the short details card, the list would leave a hole. */
@media (min-width: 1280px) {
  .video-layout:not(.video-layout-theatre) {
    grid-template-columns: minmax(0, 1fr) 360px;
    grid-template-areas:
      "player rail"
      "info rail";
    grid-template-rows: auto 1fr;
  }

  .video-layout:not(.video-layout-theatre) .video-area-player {
    grid-area: player;
  }

  .video-layout:not(.video-layout-theatre) .video-area-info {
    grid-area: info;
    align-self: start;
  }

  /* Beside the player the list takes the column's height instead of setting it. */
  .video-layout:not(.video-layout-theatre) .video-area-rail {
    grid-area: rail;
    position: relative;
    min-height: 20rem;
  }

  .video-layout:not(.video-layout-theatre) .video-rail-inner {
    position: absolute;
    inset: 0;
    max-height: none;
  }
}
</style>
