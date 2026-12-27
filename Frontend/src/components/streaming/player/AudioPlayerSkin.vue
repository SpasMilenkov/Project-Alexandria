<script setup lang="ts">
import { useElementSize } from "@vueuse/core";
import { storeToRefs } from "pinia";
import { computed, ref, watch } from "vue";
import { useRouter } from "vue-router";

import "@/assets/player-range.css";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useFloatingPlayer } from "@/composables/useFloatingPlayer";
import { usePlayerControls } from "@/composables/usePlayerControls";
import { usePlayerModeTransition } from "@/composables/usePlayerModeTransition";
import { useSeekScrub } from "@/composables/useSeekScrub";
import { useVolumePopout } from "@/composables/useVolumePopout";
import { usePlayerStore } from "@/stores/stream-player";
import { formatPlaybackTime } from "@/utils/date-formatters";
import { percentOf } from "@/utils/math";

import PlayerArtwork from "./PlayerArtwork.vue";
import PlayerQueue from "./PlayerQueue.vue";
import PlayerSettings from "./PlayerSettings.vue";
import VolumeBubble from "./VolumeBubble.vue";
import VolumeLevel from "./VolumeLevel.vue";

const router = useRouter();
const store = usePlayerStore();
const {
  activeFile,
  isAudio,
  hasNext,
  hasPrevious,
  repeatMode,
  context,
  orderBusy,
  currentTime,
  duration,
  volume,
  engineBuffering,
  engineLoadError,
  lyricsOpen,
} = storeToRefs(store);

const trackDetailsTo = computed(() =>
  activeFile.value
    ? { name: "track-details" as const, params: { fileId: activeFile.value.fileId } }
    : null,
);

const trackMenuItems = [
  [
    {
      label: "Track details",
      icon: "i-lucide-info",
      onSelect: () => {
        store.closeTransientSurfaces();
        if (trackDetailsTo.value) void router.push(trackDetailsTo.value);
      },
    },
  ],
];

const goToTrackDetails = () => {
  store.closeTransientSurfaces();
};

const toast = useAppToast("playback");

watch(engineLoadError, (message) => {
  if (message) toast.error("Couldn't play this track", message);
});

const isShuffled = computed(() => context.value?.shuffled ?? false);

const shuffleTitle = computed(() => {
  if (orderBusy.value) return "Starting shuffle…";
  const label = context.value?.label ?? null;
  if (!label) return "Shuffle (applies to the next thing you play)";
  if (isShuffled.value) return `Disable shuffle for ${label}`;
  return `Shuffle ${label}`;
});

const { playIcon, playLabel, muteLabel, volumeIcon, toggleMute, nudgeVolume, onVolumeWheel } =
  usePlayerControls();

const repeatIcon = computed(() => {
  if (repeatMode.value === "one") return "i-lucide-repeat-1";
  return "i-lucide-repeat";
});

const shuffleToggleClass = computed(() => {
  if (isShuffled.value) return "text-primary";
  return "text-gray-500 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100";
});

const repeatToggleClass = computed(() => {
  if (repeatMode.value === "all" || repeatMode.value === "one") return "text-primary";
  return "text-gray-500 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100";
});

const lyricsEnabled = import.meta.env.VITE_LYRICS_ENABLED === "true";

const lyricsToggleClass = computed(() => {
  if (lyricsOpen.value) return "text-primary";
  return "text-gray-500 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100";
});
const cardRef = ref<HTMLDivElement | null>(null);
const layoutRef = ref<HTMLDivElement | null>(null);

const {
  shownSeconds: seekSeconds,
  onRangeInput: onSeekInput,
  onRangeChange: onSeekChange,
} = useSeekScrub({ currentTime, seek: (seconds) => store.seek(seconds) });

const seekProgress = computed(() => percentOf(seekSeconds.value, duration.value));

const onVolumeInput = (e: Event) => {
  store.setVolume(Number((e.target as HTMLInputElement).value));
};

const volumeRef = ref<HTMLDivElement | null>(null);
const volumeShown = useVolumePopout(volumeRef);

// The handle is 12px wide and stays inside the track at both ends.
const volumeHandleLeft = computed(() => `calc(6px + ${volume.value} * (100% - 12px))`);

const activeFileName = computed(
  () => activeFile.value?.title ?? activeFile.value?.fileName ?? null,
);
const activeArtistName = computed(() => activeFile.value?.artist ?? null);

const isBuffering = engineBuffering;

type PlayerMode = "pip" | "strip";
const playerMode = ref<PlayerMode>("strip");
const isMinimized = computed(() => playerMode.value === "pip");
const isStrip = computed(() => playerMode.value === "strip");

// A narrow strip has no room for the horizontal slider, so it moves into a vertical
// popover above the mute button.
const COMPACT_VOLUME_WIDTH = 1024;
const { width: cardContentWidth } = useElementSize(cardRef);
const isCompactVolume = computed(
  () => isStrip.value && cardContentWidth.value < COMPACT_VOLUME_WIDTH,
);
const volumePopoverOpen = ref(false);

const onVolumePopoverOpen = (open: boolean) => {
  volumePopoverOpen.value = open && isCompactVolume.value;
};

watch(isCompactVolume, (compact) => {
  if (!compact) volumePopoverOpen.value = false;
});

const { floatingStyle, isDragging } = useFloatingPlayer({
  card: cardRef,
  isFloating: () => isMinimized.value,
});

const modeIcon = computed(() => {
  if (playerMode.value === "strip") return "i-lucide-picture-in-picture-2";
  return "i-lucide-panel-bottom";
});

const cardVariantClass = computed(() => {
  if (isStrip.value) return "w-full rounded-3xl shadow-xl";

  const floating = "w-88 rounded-2xl shadow-2xl touch-none select-none";
  if (isDragging.value) return `${floating} cursor-grabbing`;
  return `${floating} cursor-grab`;
});

const playerAreaClass = computed(() => {
  if (isStrip.value) return "h-19";
  return "";
});

const { isSwitching, toggle: cycleMode } = usePlayerModeTransition({
  card: cardRef,
  layout: layoutRef,
  mode: playerMode,
  beforeChange: () => store.closeTransientSurfaces(),
});

watch(playerMode, (m) => store.setPlayerMode(m), { immediate: true });
</script>

<template>
  <div
    ref="layoutRef"
    class="relative isolate hidden md:block w-full"
    :class="{
      'h-0': playerMode === 'pip',
      'z-40': isMinimized || isSwitching,
      'z-30': isStrip && !isSwitching,
      'px-3 pb-1': isStrip,
    }"
  >
    <div
      ref="cardRef"
      class="@container player-card frosted-glass glass-surface-strong border border-gray-200/70 dark:border-gray-700/70 overflow-hidden"
      :class="[cardVariantClass, { minimized: isMinimized, strip: isStrip }]"
      :style="floatingStyle"
    >
      <!--
        Player area.
        Pip: the mini player card, dragged by any part that is not a control.
        Strip: the grid zone below spans the full row width.
      -->
      <div class="relative" :class="playerAreaClass">
        <!-- Mini player: what is playing, the seek row, and one row of controls -->
        <div v-if="!isStrip" class="flex flex-col gap-1 p-3">
          <div class="flex items-start gap-3">
            <RouterLink
              v-if="trackDetailsTo"
              :to="trackDetailsTo"
              data-player-artwork-frame
              class="size-14 rounded-xl overflow-hidden bg-gray-500/15 flex-shrink-0"
              aria-label="Open track details"
              @click="goToTrackDetails"
            >
              <PlayerArtwork
                :file="activeFile"
                :alt="activeFileName ?? ''"
                icon-class="w-6 h-6 text-gray-500 dark:text-gray-400"
              />
            </RouterLink>
            <div class="flex-1 min-w-0 self-center">
              <RouterLink
                v-if="trackDetailsTo"
                :to="trackDetailsTo"
                class="block text-sm font-semibold truncate text-gray-900 dark:text-gray-100 hover:underline"
                :title="activeFileName ?? 'Unknown'"
                @click="goToTrackDetails"
              >
                {{ activeFileName ?? "Unknown" }}
              </RouterLink>
              <p
                v-if="activeArtistName"
                class="text-xs truncate text-gray-600 dark:text-gray-400 m-0"
                :title="activeArtistName"
              >
                {{ activeArtistName }}
              </p>
            </div>
            <div class="-mt-1 -mr-1 flex flex-shrink-0">
              <button
                class="size-8 rounded-lg flex items-center justify-center text-gray-500 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100 transition-colors"
                title="Dock to strip"
                aria-label="Dock to strip"
                data-player-mode-toggle="pip"
                @click="cycleMode"
              >
                <UIcon :name="modeIcon" class="size-4" />
              </button>
              <button
                class="size-8 rounded-lg flex items-center justify-center text-gray-500 dark:text-gray-400 hover:text-red-500 dark:hover:text-red-400 transition-colors"
                title="Close player"
                aria-label="Close player"
                @click="store.closePlayer()"
              >
                <UIcon name="i-lucide-x" class="size-4" />
              </button>
            </div>
          </div>

          <div class="flex items-center gap-2">
            <span class="seek-time flex-shrink-0 text-gray-600 dark:text-gray-400">{{
              formatPlaybackTime(seekSeconds)
            }}</span>
            <input
              type="range"
              class="audio-player-range transport-seek flex-1 min-w-0"
              :style="{ '--player-range-fill': `${seekProgress}%` }"
              min="0"
              :max="duration || 0"
              step="1"
              :value="seekSeconds"
              aria-label="Seek"
              :aria-valuetext="`${formatPlaybackTime(seekSeconds)} of ${formatPlaybackTime(duration)}`"
              @input="onSeekInput"
              @change="onSeekChange"
            />
            <span class="seek-time flex-shrink-0 text-gray-600 dark:text-gray-400">{{
              formatPlaybackTime(duration)
            }}</span>
          </div>

          <div class="grid grid-cols-[1fr_auto_1fr] items-center">
            <div class="flex items-center">
              <button
                class="size-8 rounded-lg flex items-center justify-center transition-colors"
                :class="shuffleToggleClass"
                :disabled="orderBusy"
                :title="shuffleTitle"
                :aria-label="shuffleTitle"
                @click="store.toggleShuffle()"
              >
                <BlockSpinner v-if="orderBusy" :size="16" />
                <UIcon v-else name="i-lucide-shuffle" class="size-4" />
              </button>
              <button
                class="size-8 rounded-lg flex items-center justify-center transition-colors"
                :class="repeatToggleClass"
                title="Repeat"
                aria-label="Repeat"
                @click="store.toggleLoop()"
              >
                <UIcon :name="repeatIcon" class="size-4" />
              </button>
            </div>

            <div class="flex items-center gap-2">
              <button
                class="size-9 rounded-lg flex items-center justify-center text-gray-700 dark:text-gray-200 hover:text-gray-900 dark:hover:text-white disabled:opacity-30 disabled:cursor-not-allowed transition-colors"
                :disabled="!hasPrevious"
                title="Previous"
                aria-label="Previous"
                @click="store.previous()"
              >
                <UIcon name="i-lucide-skip-back" class="size-5 icon-solid" />
              </button>
              <button
                class="size-10 rounded-full flex items-center justify-center bg-primary text-white hover:opacity-90 disabled:opacity-30 disabled:cursor-not-allowed transition-opacity"
                :disabled="!activeFile"
                :title="playLabel"
                :aria-label="playLabel"
                data-player-transport-focus
                @click="store.togglePlay()"
              >
                <BlockSpinner v-if="isBuffering" :size="20" />
                <UIcon v-else :name="playIcon" class="size-5 icon-solid" />
              </button>
              <button
                class="size-9 rounded-lg flex items-center justify-center text-gray-700 dark:text-gray-200 hover:text-gray-900 dark:hover:text-white disabled:opacity-30 disabled:cursor-not-allowed transition-colors"
                :disabled="!hasNext"
                title="Next"
                aria-label="Next"
                @click="store.next()"
              >
                <UIcon name="i-lucide-skip-forward" class="size-5 icon-solid" />
              </button>
            </div>

            <div class="flex items-center justify-end">
              <PlayerQueue compact />
              <PlayerSettings compact />
              <button
                v-if="lyricsEnabled"
                class="size-8 rounded-lg flex items-center justify-center transition-colors"
                :class="lyricsToggleClass"
                title="Lyrics"
                aria-label="Lyrics"
                :aria-pressed="lyricsOpen"
                @click="store.toggleLyrics()"
              >
                <UIcon name="i-lucide-scroll-text" class="size-4" />
              </button>
            </div>
          </div>
        </div>

        <!-- Strip zones: artwork and details, centered transport and seek, utilities -->
        <div
          v-if="isStrip"
          id="audio-strip"
          class="h-19 grid grid-cols-[minmax(3rem,1fr)_minmax(240px,1.6fr)_minmax(max-content,1fr)] items-center gap-4 @min-[1000px]:gap-6 px-4"
        >
          <div class="flex items-center gap-3 min-w-0">
            <RouterLink
              v-if="trackDetailsTo"
              :to="trackDetailsTo"
              data-player-artwork-frame
              class="size-12 rounded-xl overflow-hidden bg-gray-500/15 shadow-md flex-shrink-0"
              aria-label="Open track details"
              @click="goToTrackDetails"
            >
              <PlayerArtwork
                :file="activeFile"
                :alt="activeFileName ?? ''"
                icon-class="w-6 h-6 text-gray-400 dark:text-white/30"
              />
            </RouterLink>
            <div
              v-else
              data-player-artwork-frame
              class="size-12 rounded-xl overflow-hidden bg-gray-500/15 shadow-md flex-shrink-0"
            >
              <PlayerArtwork :file="null" />
            </div>
            <div class="flex-1 min-w-0 max-w-72">
              <RouterLink
                v-if="trackDetailsTo"
                :to="trackDetailsTo"
                class="block text-sm font-semibold truncate text-gray-900 dark:text-gray-100 m-0 hover:underline"
                :title="activeFileName ?? 'Unknown'"
                @click="goToTrackDetails"
              >
                {{ activeFileName ?? "Unknown" }}
              </RouterLink>
              <p v-else class="text-sm font-semibold truncate text-gray-900 dark:text-gray-100 m-0">
                Unknown
              </p>
              <p
                v-if="activeArtistName"
                class="text-xs truncate text-gray-600 dark:text-gray-400 m-0"
                :title="activeArtistName"
              >
                {{ activeArtistName }}
              </p>
            </div>
          </div>

          <div
            class="flex flex-col justify-center justify-self-center w-full max-w-[560px] min-w-0"
          >
            <div class="flex items-center justify-center gap-1">
              <button
                class="size-9 rounded-lg flex items-center justify-center transition-colors"
                :class="shuffleToggleClass"
                :disabled="orderBusy"
                :title="shuffleTitle"
                :aria-label="shuffleTitle"
                @click="store.toggleShuffle()"
              >
                <BlockSpinner v-if="orderBusy" :size="20" />
                <UIcon v-else name="i-lucide-shuffle" class="w-5 h-5" />
              </button>
              <button
                class="size-9 rounded-lg flex items-center justify-center text-gray-700 dark:text-gray-200 hover:text-gray-900 dark:hover:text-white disabled:opacity-30 disabled:cursor-not-allowed transition-colors"
                :disabled="!hasPrevious"
                title="Previous"
                aria-label="Previous"
                @click="store.previous()"
              >
                <UIcon name="i-lucide-skip-back" class="w-6 h-6 icon-solid" />
              </button>
              <button
                class="size-10 mx-1 rounded-full flex-shrink-0 flex items-center justify-center bg-primary text-white shadow-md hover:opacity-90 disabled:opacity-30 disabled:cursor-not-allowed transition-opacity"
                :disabled="!activeFile"
                :title="playLabel"
                :aria-label="playLabel"
                data-player-transport-focus
                @click="store.togglePlay()"
              >
                <BlockSpinner v-if="isBuffering" :size="24" />
                <UIcon v-else :name="playIcon" class="w-6 h-6 icon-solid" />
              </button>
              <button
                class="size-9 rounded-lg flex items-center justify-center text-gray-700 dark:text-gray-200 hover:text-gray-900 dark:hover:text-white disabled:opacity-30 disabled:cursor-not-allowed transition-colors"
                :disabled="!hasNext"
                title="Next"
                aria-label="Next"
                @click="store.next()"
              >
                <UIcon name="i-lucide-skip-forward" class="w-6 h-6 icon-solid" />
              </button>
              <button
                class="size-9 rounded-lg flex items-center justify-center transition-colors"
                :class="repeatToggleClass"
                title="Repeat"
                aria-label="Repeat"
                @click="store.toggleLoop()"
              >
                <UIcon :name="repeatIcon" class="w-5 h-5" />
              </button>
            </div>
            <div class="-mb-1.5 flex items-center gap-2">
              <span class="seek-time flex-shrink-0 text-gray-500 dark:text-gray-500">{{
                formatPlaybackTime(seekSeconds)
              }}</span>
              <input
                type="range"
                class="audio-player-range transport-seek flex-1 min-w-0"
                :style="{ '--player-range-fill': `${seekProgress}%` }"
                min="0"
                :max="duration || 0"
                step="1"
                :value="seekSeconds"
                aria-label="Seek"
                :aria-valuetext="`${formatPlaybackTime(seekSeconds)} of ${formatPlaybackTime(duration)}`"
                @input="onSeekInput"
                @change="onSeekChange"
              />
              <span class="seek-time flex-shrink-0 text-gray-500 dark:text-gray-500">{{
                formatPlaybackTime(duration)
              }}</span>
            </div>
          </div>

          <div class="flex items-center justify-end gap-2">
            <div class="flex items-center gap-0.5 rounded-full bg-gray-500/10 px-1">
              <div
                ref="volumeRef"
                class="flex items-center flex-shrink-0"
                :class="{ 'pr-1': !isCompactVolume }"
                @wheel="onVolumeWheel"
              >
                <!-- The compact slider lives in a portal that closes when the mute button loses
                     focus, so the button itself takes the arrow keys. -->
                <UPopover
                  mode="hover"
                  :open="volumePopoverOpen"
                  :open-delay="100"
                  :close-delay="200"
                  :content="{ side: 'top', sideOffset: 12 }"
                  :ui="{
                    content:
                      'frosted-glass glass-surface-strong rounded-full border border-gray-200/70 dark:border-gray-700/70 shadow-xl ring-0',
                  }"
                  @update:open="onVolumePopoverOpen"
                >
                  <button
                    class="w-10 h-10 flex-shrink-0 rounded-lg flex items-center justify-center text-gray-500 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100 transition-colors"
                    :title="muteLabel"
                    :aria-label="muteLabel"
                    @click="toggleMute"
                    @keydown.up.prevent="nudgeVolume(1)"
                    @keydown.down.prevent="nudgeVolume(-1)"
                  >
                    <UIcon :name="volumeIcon" class="w-5 h-5" />
                  </button>

                  <template #content>
                    <div
                      class="flex flex-col items-center gap-2 px-2 pt-4 pb-3"
                      @wheel="onVolumeWheel"
                    >
                      <!-- Rotated rather than writing-mode, so the shared track and thumb styles apply as-is. -->
                      <div class="relative w-6 h-28">
                        <input
                          type="range"
                          class="audio-player-range absolute top-1/2 left-1/2 w-28 -translate-x-1/2 -translate-y-1/2 -rotate-90"
                          :style="{ '--player-range-fill': `${volume * 100}%` }"
                          :min="0"
                          :max="1"
                          :step="0.02"
                          :value="volume"
                          aria-label="Volume"
                          aria-orientation="vertical"
                          :aria-valuetext="`${Math.round(volume * 100)} percent`"
                          @input="onVolumeInput"
                        />
                      </div>
                      <!-- Wide enough for 100%, so the popover never changes size. -->
                      <VolumeLevel
                        :volume="volume"
                        class="w-12 text-lg text-gray-900 dark:text-gray-100"
                      />
                    </div>
                  </template>
                </UPopover>
                <div v-if="!isCompactVolume" class="relative flex w-24 flex-shrink-0">
                  <input
                    type="range"
                    class="audio-player-range volume-slider w-full"
                    :style="{ '--player-range-fill': `${volume * 100}%` }"
                    :min="0"
                    :max="1"
                    :step="0.02"
                    :value="volume"
                    aria-label="Volume"
                    :aria-valuetext="`${Math.round(volume * 100)} percent`"
                    @input="onVolumeInput"
                  />
                  <!-- The card clips what leaves it, so the bubble floats above the page and is
                       tied to a point that follows the slider handle. -->
                  <UTooltip
                    :open="volumeShown"
                    :content="{ side: 'top', sideOffset: 7, updatePositionStrategy: 'always' }"
                    :ui="{
                      content:
                        'pointer-events-none h-auto overflow-visible rounded-none bg-transparent p-0 shadow-none ring-0',
                    }"
                  >
                    <span
                      class="pointer-events-none absolute top-0 size-px"
                      :style="{ left: volumeHandleLeft }"
                    />

                    <template #content>
                      <VolumeBubble
                        :volume="volume"
                        class="border border-gray-200/70 text-gray-900 frosted-glass glass-surface-strong dark:border-gray-700/70 dark:text-gray-100"
                      />
                    </template>
                  </UTooltip>
                </div>
              </div>

              <PlayerQueue />
              <PlayerSettings />
              <button
                v-if="lyricsEnabled"
                class="w-10 h-10 flex-shrink-0 rounded-lg flex items-center justify-center transition-colors"
                :class="lyricsToggleClass"
                title="Lyrics"
                aria-label="Lyrics"
                :aria-pressed="lyricsOpen"
                @click="store.toggleLyrics()"
              >
                <UIcon name="i-lucide-scroll-text" class="w-5 h-5" />
              </button>
              <UDropdownMenu :items="trackMenuItems" :content="{ align: 'end' }">
                <button
                  class="w-10 h-10 flex-shrink-0 rounded-lg flex items-center justify-center text-gray-500 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100 transition-colors"
                  title="More options"
                  aria-label="More options"
                >
                  <UIcon name="i-lucide-ellipsis" class="w-5 h-5" />
                </button>
              </UDropdownMenu>
            </div>

            <div class="flex items-center gap-0.5 flex-shrink-0">
              <button
                class="hidden @min-[900px]:flex w-10 h-10 rounded-lg items-center justify-center text-gray-500 dark:text-gray-400 hover:text-gray-900 dark:hover:text-gray-100 transition-colors"
                title="Mini player"
                aria-label="Mini player"
                data-player-mode-toggle="strip"
                @click="cycleMode"
              >
                <UIcon :name="modeIcon" class="w-5 h-5" />
              </button>
              <button
                class="w-10 h-10 rounded-lg flex items-center justify-center text-gray-500 dark:text-gray-400 hover:text-red-500 dark:hover:text-red-400 transition-colors"
                title="Close player"
                aria-label="Close player"
                @click="store.closePlayer()"
              >
                <UIcon name="i-lucide-x" class="w-5 h-5" />
              </button>
            </div>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style>
.player-card.player-motion-live,
.player-card.player-motion-snapshot {
  background: transparent !important;
  border-color: transparent !important;
  -webkit-backdrop-filter: none !important;
  backdrop-filter: none !important;
}

.player-card.player-motion-live {
  position: relative;
  z-index: 2;
}

.player-motion-live [data-player-artwork] {
  visibility: hidden;
}

.player-motion-live [data-player-artwork-frame],
.player-motion-snapshot [data-player-artwork-frame] {
  background: transparent !important;
}

.player-motion-snapshot,
.player-motion-snapshot * {
  animation: none !important;
  transition: none !important;
}

.player-motion-artwork {
  object-fit: cover;
  overflow: hidden;
}

.player-card .seek-time {
  font-size: 0.6875rem;
  font-variant-numeric: tabular-nums;
}

.player-card .transport-seek,
.player-card .volume-slider {
  cursor: pointer;
}

@media (prefers-reduced-motion: reduce) {
  .player-card,
  .player-card * {
    transition: none !important;
    animation: none !important;
  }
}
</style>
