<script setup lang="ts">
// oxlint-disable max-lines
import { useEventListener } from "@vueuse/core";
import { storeToRefs } from "pinia";
import { computed, onMounted, onUnmounted, ref, watch } from "vue";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import VolumeBubble from "@/components/streaming/player/VolumeBubble.vue";
import VideoAutoplayCard from "@/components/streaming/video/VideoAutoplayCard.vue";
import VideoSeekBar from "@/components/streaming/video/VideoSeekBar.vue";
import VideoSettingsMenu from "@/components/streaming/video/VideoSettingsMenu.vue";
import { usePlayerControls } from "@/composables/usePlayerControls";
import { useVideoSurface } from "@/composables/useSharedVideo";
import { useVideoFullscreen } from "@/composables/useVideoFullscreen";
import { useVolumePopout } from "@/composables/useVolumePopout";
import { usePlayerStore } from "@/stores/stream-player";
import { formatPlaybackTime } from "@/utils/date-formatters";

const {
  theatre = false,
  canTheatre = true,
  restartFileId = null,
} = defineProps<{
  theatre?: boolean;
  canTheatre?: boolean;
  // A file the page asked to play from the start, so its saved spot is skipped once.
  restartFileId?: string | null;
}>();

const emit = defineEmits<{
  toggleTheatre: [];
  restartHandled: [];
}>();

const SEEK_STEP_SECONDS = 10;
const CHROME_IDLE_MS = 2500;
const RESUMED_TOAST_MS = 8000;

const store = usePlayerStore();
const {
  activeFile,
  hasNext,
  isPlaying,
  currentTime,
  duration,
  videoAutoplay,
  autoplayCountdown,
  volume,
  upNextItems,
  engineBuffering: isBuffering,
  engineLoadError: loadError,
} = storeToRefs(store);

const rootRef = ref<HTMLDivElement | null>(null);
const slotRef = ref<HTMLDivElement | null>(null);

const consumeRestart = (fileId: string) => {
  if (restartFileId !== fileId) return false;

  emit("restartHandled");
  return true;
};

const { video, autoResumedAt } = useVideoSurface({ consumeRestart, slot: slotRef });
const { isFullscreen, toggleFullscreen } = useVideoFullscreen(rootRef, video);

const hasFile = computed(() => activeFile.value?.isVideo ?? false);

const nextFile = computed(() => upNextItems.value[0]?.file ?? null);

const showBigPlay = computed(
  () =>
    hasFile.value &&
    !isPlaying.value &&
    !isBuffering.value &&
    !loadError.value &&
    autoplayCountdown.value === null,
);

// Seeking

const bufferedEnd = ref(0);

const syncBuffered = () => {
  const element = video.value;
  if (!element) return;

  const position = element.currentTime;
  let end = 0;
  for (let index = 0; index < element.buffered.length; index++) {
    const startsBefore = element.buffered.start(index) <= position + 0.5;
    const endsAfter = element.buffered.end(index) >= position;
    if (startsBefore && endsAfter) end = element.buffered.end(index);
  }

  bufferedEnd.value = end;
};

watch(video, syncBuffered, { immediate: true });
useEventListener(video, ["progress", "timeupdate"], syncBuffered);

const { playLabel, muteLabel, volumeIcon, toggleMute, onVolumeWheel, seekTo } = usePlayerControls();

const seekBy = (delta: number) => {
  seekTo(currentTime.value + delta);
};

const seekBack = () => seekBy(-SEEK_STEP_SECONDS);
const seekForward = () => seekBy(SEEK_STEP_SECONDS);

const showRemaining = ref(false);

const timeLabel = computed(() => {
  const total = formatPlaybackTime(duration.value);
  if (showRemaining.value) {
    return `-${formatPlaybackTime(duration.value - currentTime.value)} / ${total}`;
  }
  return `${formatPlaybackTime(currentTime.value)} / ${total}`;
});

const toggleRemaining = () => {
  showRemaining.value = !showRemaining.value;
};

// Resume: the engine starts at the saved spot on its own; the page reports it and offers the way back.

const resumedAt = ref<number | null>(null);
let resumedTimer: ReturnType<typeof setTimeout> | null = null;

const clearResumed = () => {
  if (resumedTimer !== null) clearTimeout(resumedTimer);
  resumedTimer = null;
  resumedAt.value = null;
};

watch(autoResumedAt, (position) => {
  if (position === null) return;

  clearResumed();
  resumedAt.value = position;
  resumedTimer = setTimeout(clearResumed, RESUMED_TOAST_MS);
});

watch(
  () => activeFile.value?.fileId,
  () => clearResumed(),
);

const startOver = () => {
  seekTo(0);
  clearResumed();
};

const handlePlayToggle = () => {
  store.togglePlay();
};

const showTheatreButton = computed(() => canTheatre && !isFullscreen.value);
const theatreLabel = computed(() => {
  if (theatre) return "Default view";
  return "Theatre mode";
});

const onToggleTheatre = () => emit("toggleTheatre");

// Volume

const onVolumeInput = (event: Event) => {
  store.setVolume(Number((event.target as HTMLInputElement).value));
};

const volumeRef = ref<HTMLDivElement | null>(null);
const volumeShown = useVolumePopout(volumeRef);

// Settings menu

const settingsOpen = ref(false);
const settingsBtnRef = ref<HTMLButtonElement | null>(null);
const settingsMenuRef = ref<HTMLDivElement | null>(null);

const toggleSettings = () => {
  settingsOpen.value = !settingsOpen.value;
};

const closeSettings = () => {
  settingsOpen.value = false;
};

const onDocumentPointerDown = (event: PointerEvent) => {
  if (!settingsOpen.value) return;

  const target = event.target as Node;
  const inMenu = settingsMenuRef.value?.contains(target) ?? false;
  const onButton = settingsBtnRef.value?.contains(target) ?? false;
  if (!inMenu && !onButton) closeSettings();
};

const onDocumentKeydown = (event: KeyboardEvent) => {
  if (event.key === "Escape") closeSettings();
};

watch(
  () => store.transientEpoch,
  () => closeSettings(),
);

// Controls hide while playing once the pointer rests; a tap toggles them on touch screens.

const pointerActive = ref(false);
let idleTimer: ReturnType<typeof setTimeout> | null = null;

const clearIdleTimer = () => {
  if (idleTimer !== null) clearTimeout(idleTimer);
  idleTimer = null;
};

const wakeChrome = () => {
  pointerActive.value = true;
  clearIdleTimer();
  idleTimer = setTimeout(() => {
    pointerActive.value = false;
  }, CHROME_IDLE_MS);
};

// Turning the wheel does not move the pointer, so without this the bar would hide mid-scroll.
const onVolumeBarWheel = (event: WheelEvent) => {
  wakeChrome();
  onVolumeWheel(event);
};

const chromeShown = computed(
  () =>
    !isPlaying.value ||
    pointerActive.value ||
    settingsOpen.value ||
    autoplayCountdown.value !== null,
);

const onStagePointerMove = (event: PointerEvent) => {
  if (event.pointerType === "touch") return;
  wakeChrome();
};

const onStagePointerLeave = () => {
  clearIdleTimer();
  pointerActive.value = false;
};

let isTouch = false;

const onStagePointerDown = (event: PointerEvent) => {
  isTouch = event.pointerType === "touch";

  if (event.pointerType !== "touch") {
    wakeChrome();
    return;
  }

  const onControl = (event.target as HTMLElement).closest(".vps-interactive") !== null;
  if (onControl || !chromeShown.value) {
    wakeChrome();
    return;
  }

  clearIdleTimer();
  pointerActive.value = false;
};

// Touch screens use the buttons, since a tap there brings the controls up.
let wasPlaying = false;

const onPictureClick = (event: MouseEvent) => {
  if (!hasFile.value || isTouch || event.detail > 1) return;

  wasPlaying = isPlaying.value;
  store.togglePlay();
};

// The first click of the pair already played or paused, so that is put back.
const onPictureDoubleClick = () => {
  if (hasFile.value && !isTouch) {
    if (wasPlaying) store.play();
    else store.pause();
  }

  toggleFullscreen();
};

const stageClass = computed(() => ({
  "vps-theatre": theatre,
  "vps-chrome-hidden": hasFile.value && !chromeShown.value,
}));

// Lifecycle

onMounted(() => {
  document.addEventListener("pointerdown", onDocumentPointerDown, { capture: true });
  document.addEventListener("keydown", onDocumentKeydown);
});

onUnmounted(() => {
  document.removeEventListener("pointerdown", onDocumentPointerDown, { capture: true });
  document.removeEventListener("keydown", onDocumentKeydown);
  clearIdleTimer();
  clearResumed();
});

defineExpose({ toggleFullscreen, toggleMute, seekBy });
</script>

<template>
  <div ref="rootRef" class="vps-root border border-gray-200/70 dark:border-gray-700/70">
    <div
      class="vps-stage"
      :class="stageClass"
      @pointermove="onStagePointerMove"
      @pointerleave="onStagePointerLeave"
      @pointerdown="onStagePointerDown"
    >
      <div
        ref="slotRef"
        class="vps-picture"
        @click="onPictureClick"
        @dblclick="onPictureDoubleClick"
      />

      <Transition name="vps-fade">
        <div v-if="!hasFile" class="vps-placeholder">
          <UIcon name="i-lucide-circle-play" class="h-14 w-14" />
          <p>Pick a video to start watching</p>
        </div>
      </Transition>

      <Transition name="vps-fade">
        <div v-if="isBuffering && hasFile && !loadError" class="vps-center-layer">
          <BlockSpinner :size="40" class="text-white" />
        </div>
      </Transition>

      <Transition name="vps-fade">
        <button
          v-if="showBigPlay"
          type="button"
          class="vps-bigplay vps-interactive"
          aria-label="Play"
          @click="store.play()"
        >
          <UIcon name="i-lucide-play" class="h-8 w-8 icon-solid" />
        </button>
      </Transition>

      <div v-if="hasFile && !loadError" class="vps-touch-cluster">
        <button
          type="button"
          class="vps-btn vps-btn-touch vps-interactive"
          aria-label="Back 10 seconds"
          @click="seekBack"
        >
          <UIcon name="i-lucide-rotate-ccw" class="h-6 w-6" />
        </button>
        <button
          type="button"
          class="vps-btn vps-btn-touch vps-btn-touch-main vps-interactive"
          :aria-label="playLabel"
          @click="handlePlayToggle"
        >
          <UIcon v-if="isPlaying" name="i-lucide-pause" class="h-7 w-7 icon-solid" />
          <UIcon v-else name="i-lucide-play" class="h-7 w-7 icon-solid" />
        </button>
        <button
          type="button"
          class="vps-btn vps-btn-touch vps-interactive"
          aria-label="Forward 10 seconds"
          @click="seekForward"
        >
          <UIcon name="i-lucide-rotate-cw" class="h-6 w-6" />
        </button>
      </div>

      <Transition name="vps-fade">
        <div v-if="loadError" class="vps-error vps-interactive">
          <UIcon name="i-lucide-circle-alert" class="h-9 w-9 text-red-300" />
          <h3 class="vps-error-title">This video could not be played</h3>
          <p class="vps-error-text">{{ loadError }}</p>
          <div class="vps-error-actions">
            <button v-if="hasNext" type="button" class="vps-pill-primary" @click="store.next()">
              Play next video
            </button>
            <RouterLink to="/streaming/jobs" class="vps-pill-secondary">
              Open conversions
            </RouterLink>
          </div>
        </div>
      </Transition>

      <Transition name="vps-slide-up">
        <div v-if="resumedAt !== null && hasFile" class="vps-toast vps-interactive">
          <p>Resumed at {{ formatPlaybackTime(resumedAt) }}</p>
          <button type="button" class="vps-pill-secondary" @click="startOver">Start over</button>
        </div>
      </Transition>

      <Transition name="vps-slide-up">
        <VideoAutoplayCard
          v-if="autoplayCountdown !== null"
          class="vps-autoplay vps-interactive"
          :seconds="autoplayCountdown"
          :file="nextFile"
          @cancel="store.cancelAutoplay()"
          @play-now="store.next()"
        />
      </Transition>

      <Transition name="vps-fade">
        <div v-if="settingsOpen" ref="settingsMenuRef" class="vps-menu vps-interactive">
          <VideoSettingsMenu />
        </div>
      </Transition>

      <div v-if="hasFile" class="vps-chrome vps-interactive">
        <VideoSeekBar
          :current-time="currentTime"
          :duration="duration"
          :buffered-end="bufferedEnd"
          @seek="seekTo"
        />

        <div class="vps-bar">
          <div class="vps-cluster">
            <button
              type="button"
              class="vps-btn vps-wide-only"
              :title="playLabel"
              :aria-label="playLabel"
              @click="handlePlayToggle"
            >
              <UIcon v-if="isPlaying" name="i-lucide-pause" class="h-6 w-6 icon-solid" />
              <UIcon v-else name="i-lucide-play" class="h-6 w-6 icon-solid" />
            </button>
            <button
              type="button"
              class="vps-btn vps-wide-only"
              title="Back 10 seconds"
              aria-label="Back 10 seconds"
              @click="seekBack"
            >
              <UIcon name="i-lucide-rotate-ccw" class="h-5 w-5" />
            </button>
            <button
              type="button"
              class="vps-btn vps-wide-only"
              title="Forward 10 seconds"
              aria-label="Forward 10 seconds"
              @click="seekForward"
            >
              <UIcon name="i-lucide-rotate-cw" class="h-5 w-5" />
            </button>
            <button
              type="button"
              class="vps-btn"
              :disabled="!hasNext"
              title="Next video"
              aria-label="Next video"
              @click="store.next()"
            >
              <UIcon name="i-lucide-skip-forward" class="h-5 w-5 icon-solid" />
            </button>

            <div ref="volumeRef" class="vps-volume" @wheel="onVolumeBarWheel">
              <button
                type="button"
                class="vps-btn"
                :title="muteLabel"
                :aria-label="muteLabel"
                @click="toggleMute"
              >
                <UIcon :name="volumeIcon" class="h-5 w-5" />
              </button>
              <div class="vps-volume-slider">
                <div class="vps-volume-track">
                  <span class="vps-volume-fill" :style="{ width: `${volume * 100}%` }" />
                </div>
                <input
                  type="range"
                  min="0"
                  max="1"
                  step="0.02"
                  :value="volume"
                  class="vps-volume-input"
                  aria-label="Volume"
                  :aria-valuetext="`${Math.round(volume * 100)} percent`"
                  @input="onVolumeInput"
                />
                <div
                  class="vps-volume-popout"
                  :class="{ 'vps-volume-popout-on': volumeShown }"
                  :style="{ left: `${volume * 100}%` }"
                >
                  <VolumeBubble :volume="volume" class="vps-volume-bubble" />
                </div>
              </div>
            </div>

            <button
              type="button"
              class="vps-time"
              title="Switch between elapsed and remaining time"
              @click="toggleRemaining"
            >
              {{ timeLabel }}
            </button>
          </div>

          <div class="vps-cluster">
            <button
              type="button"
              class="vps-autoplay-toggle"
              :class="{ 'vps-autoplay-on': videoAutoplay }"
              title="Play the next video when this one ends"
              aria-label="Autoplay"
              :aria-pressed="videoAutoplay"
              @click="store.toggleVideoAutoplay()"
            >
              <span class="vps-autoplay-label">Autoplay</span>
              <span class="vps-switch" aria-hidden="true" />
            </button>
            <button
              ref="settingsBtnRef"
              type="button"
              class="vps-btn"
              :class="{ 'vps-btn-on': settingsOpen }"
              title="Quality, speed and repeat"
              aria-label="Playback settings"
              :aria-expanded="settingsOpen"
              @click="toggleSettings"
            >
              <UIcon name="i-lucide-settings-2" class="h-5 w-5" />
            </button>
            <button
              v-if="showTheatreButton"
              type="button"
              class="vps-btn"
              :class="{ 'vps-btn-on': theatre }"
              :title="theatreLabel"
              :aria-label="theatreLabel"
              :aria-pressed="theatre"
              @click="onToggleTheatre"
            >
              <UIcon name="i-lucide-rectangle-horizontal" class="h-5 w-5" />
            </button>
            <button
              type="button"
              class="vps-btn"
              :title="isFullscreen ? 'Exit fullscreen' : 'Fullscreen'"
              :aria-label="isFullscreen ? 'Exit fullscreen' : 'Fullscreen'"
              @click="toggleFullscreen"
            >
              <UIcon v-if="isFullscreen" name="i-lucide-minimize" class="h-5 w-5" />
              <UIcon v-else name="i-lucide-maximize" class="h-5 w-5" />
            </button>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<style>
.vps-root {
  position: relative;
  width: 100%;
  border-radius: 0.75rem;
  overflow: hidden;
  background: #000;
}

.vps-root:fullscreen {
  width: 100%;
  height: 100%;
  border: none;
  border-radius: 0;
}

.vps-stage {
  position: relative;
  width: 100%;
  aspect-ratio: 16 / 9;
  max-height: 70vh;
  min-height: 15rem;
  overflow: hidden;
  background: #000;
  color: #fff;
  container-type: inline-size;
}

.vps-stage.vps-theatre {
  max-height: 78vh;
}

.vps-root:fullscreen .vps-stage {
  position: absolute;
  inset: 0;
  height: 100%;
  max-height: none;
  min-height: 0;
  aspect-ratio: auto;
}

.vps-stage.vps-chrome-hidden {
  cursor: none;
}

/* Holds the shared video element while this player is on screen. */
.vps-picture {
  position: absolute;
  inset: 0;
}

/* Center layers */
.vps-placeholder,
.vps-center-layer {
  position: absolute;
  inset: 0;
  z-index: 5;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 0.75rem;
  pointer-events: none;
}

.vps-placeholder {
  background: #0a0a0a;
  color: #9ca3af;
  font-size: 0.875rem;
}

.vps-bigplay {
  position: absolute;
  left: 50%;
  top: 46%;
  z-index: 12;
  display: flex;
  align-items: center;
  justify-content: center;
  width: 4.75rem;
  height: 4.75rem;
  border-radius: 50%;
  border: 1px solid rgba(255, 255, 255, 0.28);
  background: rgba(0, 0, 0, 0.5);
  color: #fff;
  transform: translate(-50%, -50%);
  -webkit-backdrop-filter: blur(var(--frost-blur));
  backdrop-filter: blur(var(--frost-blur));
  transition: background-color 150ms ease-out;
}

.vps-bigplay:hover {
  background: rgba(0, 0, 0, 0.66);
}

.vps-touch-cluster {
  position: absolute;
  left: 50%;
  top: 44%;
  z-index: 12;
  display: none;
  align-items: center;
  gap: 1.75rem;
  transform: translate(-50%, -50%);
  transition: opacity 200ms ease-out;
}

/* Error */
.vps-error {
  position: absolute;
  inset: 0;
  z-index: 14;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 0.625rem;
  padding: 0 2rem;
  text-align: center;
  background: #111113;
}

.vps-error-title {
  margin: 0;
  font-size: 1rem;
  font-weight: 600;
  color: #fff;
}

.vps-error-text {
  max-width: 28rem;
  margin: 0;
  font-size: 0.8125rem;
  line-height: 1.5;
  color: #d4d4d8;
}

.vps-error-actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: 0.5rem;
  margin-top: 0.5rem;
}

.vps-pill-primary,
.vps-pill-secondary {
  display: inline-flex;
  align-items: center;
  height: 2.25rem;
  padding: 0 0.875rem;
  border-radius: 0.5rem;
  font-size: 0.8125rem;
  white-space: nowrap;
  transition:
    background-color 120ms ease-out,
    filter 120ms ease-out;
}

.vps-pill-primary {
  background: var(--ui-primary);
  color: #fff;
  font-weight: 600;
}

.vps-pill-primary:hover {
  filter: brightness(1.1);
}

.vps-pill-secondary {
  background: rgba(255, 255, 255, 0.1);
  color: #e4e4e7;
  font-weight: 500;
}

.vps-pill-secondary:hover {
  background: rgba(255, 255, 255, 0.16);
  color: #fff;
}

/* Floating cards above the control bar */
.vps-toast {
  position: absolute;
  left: 0.875rem;
  bottom: 5.25rem;
  z-index: 13;
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.5rem 0.5rem 0.5rem 0.875rem;
  border-radius: 0.75rem;
  border: 1px solid rgba(255, 255, 255, 0.1);
  background: #18181b;
  box-shadow: 0 16px 40px rgba(0, 0, 0, 0.5);
}

.vps-toast p {
  margin: 0;
  font-size: 0.8125rem;
  color: #e4e4e7;
  font-variant-numeric: tabular-nums;
}

.vps-autoplay {
  position: absolute;
  right: 0.875rem;
  bottom: 5.25rem;
  z-index: 13;
}

.vps-menu {
  position: absolute;
  top: 0.75rem;
  right: 0.75rem;
  bottom: 5.25rem;
  z-index: 15;
  display: flex;
  align-items: flex-end;
  pointer-events: none;
}

.vps-menu > * {
  pointer-events: auto;
}

/* Control bar */
.vps-chrome {
  position: absolute;
  left: 0;
  right: 0;
  bottom: 0;
  z-index: 12;
  padding: 0.125rem 0.5rem 0.25rem;
  background: rgba(0, 0, 0, 0.6);
  -webkit-backdrop-filter: blur(var(--frost-blur));
  backdrop-filter: blur(var(--frost-blur));
  transition:
    opacity 200ms ease-out,
    transform 200ms ease-out;
}

.vps-chrome-hidden:not(:has(:focus-visible)) .vps-chrome {
  opacity: 0;
  transform: translateY(0.375rem);
  pointer-events: none;
}

.vps-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
}

.vps-cluster {
  display: flex;
  align-items: center;
  gap: 0.125rem;
  min-width: 0;
}

.vps-btn {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 2.75rem;
  height: 2.75rem;
  border-radius: 0.5rem;
  color: #d1d5db;
  transition:
    color 120ms ease-out,
    background-color 120ms ease-out;
}

.vps-btn:hover:not(:disabled) {
  background: rgba(255, 255, 255, 0.1);
  color: #fff;
}

.vps-btn:disabled {
  opacity: 0.35;
  cursor: not-allowed;
}

.vps-btn-on,
.vps-btn-on:hover:not(:disabled) {
  background: rgba(255, 255, 255, 0.14);
  color: #fff;
}

.vps-btn-touch {
  width: 3rem;
  height: 3rem;
  border-radius: 50%;
  color: #fff;
}

.vps-btn-touch-main {
  width: 4rem;
  height: 4rem;
  border: 1px solid rgba(255, 255, 255, 0.28);
  background: rgba(0, 0, 0, 0.45);
}

.vps-time {
  height: 2.75rem;
  padding: 0 0.625rem;
  border-radius: 0.5rem;
  font-size: 0.8125rem;
  color: #e5e7eb;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.vps-time:hover {
  background: rgba(255, 255, 255, 0.1);
}

/* Volume: the slider slides out from the mute button */
.vps-volume {
  display: flex;
  align-items: center;
}

/* Above the slider handle. It stays inside the player, or fullscreen would hide it. */
.vps-volume-popout {
  position: absolute;
  bottom: calc(100% + 0.25rem);
  opacity: 0;
  pointer-events: none;
  transform: translateX(-50%);
  transition: opacity 100ms ease-out;
}

.vps-volume-popout-on {
  opacity: 1;
}

.vps-volume-bubble {
  border: 1px solid rgba(255, 255, 255, 0.1);
  background: #18181b;
  color: #fff;
}

.vps-volume-slider {
  position: relative;
  display: flex;
  align-items: center;
  width: 0;
  height: 1.375rem;
  overflow: hidden;
  opacity: 0;
  transition:
    width 150ms ease-out,
    opacity 150ms ease-out,
    margin 150ms ease-out;
}

.vps-volume:hover .vps-volume-slider,
.vps-volume:focus-within .vps-volume-slider {
  width: 5.25rem;
  margin: 0 0.625rem 0 0.125rem;
  overflow: visible;
  opacity: 1;
}

.vps-volume-track {
  position: relative;
  width: 100%;
  height: 4px;
  border-radius: 2px;
  background: rgba(255, 255, 255, 0.25);
}

.vps-volume-fill {
  position: absolute;
  left: 0;
  top: 0;
  bottom: 0;
  border-radius: 2px;
  background: #fff;
}

.vps-volume-input {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
  margin: 0;
  opacity: 0;
  cursor: pointer;
}

/* Autoplay switch */
.vps-autoplay-toggle {
  display: inline-flex;
  align-items: center;
  gap: 0.5rem;
  height: 2.75rem;
  padding: 0 0.625rem;
  border-radius: 0.5rem;
  font-size: 0.8125rem;
  color: #d1d5db;
}

.vps-autoplay-toggle:hover {
  background: rgba(255, 255, 255, 0.1);
  color: #fff;
}

.vps-switch {
  position: relative;
  flex-shrink: 0;
  width: 1.875rem;
  height: 1.125rem;
  border-radius: 9999px;
  background: rgba(255, 255, 255, 0.28);
  transition: background-color 150ms ease-out;
}

.vps-switch::after {
  content: "";
  position: absolute;
  top: 2px;
  left: 2px;
  width: 0.875rem;
  height: 0.875rem;
  border-radius: 50%;
  background: #fff;
  transition: transform 150ms ease-out;
}

.vps-autoplay-on .vps-switch {
  background: var(--ui-primary);
}

.vps-autoplay-on .vps-switch::after {
  transform: translateX(0.75rem);
}

.vps-root button:focus-visible,
.vps-root a:focus-visible {
  outline: 2px solid var(--ui-primary);
  outline-offset: 2px;
}

/* Narrow stages: transport moves to the middle, the bar keeps time and toggles */
@container (max-width: 559px) {
  .vps-wide-only,
  .vps-volume-slider,
  .vps-autoplay-label,
  .vps-bigplay {
    display: none;
  }

  .vps-touch-cluster {
    display: flex;
  }

  .vps-chrome-hidden .vps-touch-cluster {
    opacity: 0;
    pointer-events: none;
  }

  .vps-toast,
  .vps-autoplay {
    left: 0.5rem;
    right: 0.5rem;
    bottom: 4.5rem;
  }

  .vps-autoplay {
    left: auto;
  }
}

/* Transitions */
.vps-fade-enter-active {
  transition: opacity 200ms ease-out;
}

.vps-fade-leave-active {
  transition: opacity 150ms ease-in;
}

.vps-fade-enter-from,
.vps-fade-leave-to {
  opacity: 0;
}

.vps-slide-up-enter-active {
  transition:
    opacity 200ms ease-out,
    transform 200ms ease-out;
}

.vps-slide-up-leave-active {
  transition:
    opacity 150ms ease-in,
    transform 150ms ease-in;
}

.vps-slide-up-enter-from,
.vps-slide-up-leave-to {
  opacity: 0;
  transform: translateY(0.5rem);
}

@media (prefers-reduced-motion: reduce) {
  .vps-chrome,
  .vps-slide-up-enter-active,
  .vps-slide-up-leave-active {
    transition: opacity 150ms ease-out;
  }

  .vps-slide-up-enter-from,
  .vps-slide-up-leave-to,
  .vps-chrome-hidden:not(:has(:focus-visible)) .vps-chrome {
    transform: none;
  }
}
</style>
