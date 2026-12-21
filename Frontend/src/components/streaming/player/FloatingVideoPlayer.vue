<script setup lang="ts">
import { useEventListener } from "@vueuse/core";
import { storeToRefs } from "pinia";
import { computed, ref, watch } from "vue";
import { useRouter } from "vue-router";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import VideoSeekBar from "@/components/streaming/video/VideoSeekBar.vue";
import { useFloatingPlayer } from "@/composables/useFloatingPlayer";
import { useVideoSurface } from "@/composables/useSharedVideo";
import { usePlayerStore } from "@/stores/stream-player";
import { formatPlaybackTime } from "@/utils/date-formatters";

const SEEK_STEP_SECONDS = 10;
const LANDSCAPE_RATIO = 16 / 9;

const BUTTON_CLASS =
  "flex size-8 shrink-0 items-center justify-center rounded-lg text-gray-200 transition-colors hover:bg-white/15 hover:text-white";
const SEEK_BUTTON_CLASS =
  "flex size-10 items-center justify-center rounded-full text-gray-200 transition-colors hover:bg-white/15 hover:text-white";

const router = useRouter();
const store = usePlayerStore();
const {
  activeFile,
  nowPlaying,
  isPlaying,
  currentTime,
  duration,
  engineBuffering,
  engineLoadError: loadError,
  autoplayCountdown,
  upNextItems,
} = storeToRefs(store);

const cardRef = ref<HTMLElement | null>(null);
const slotRef = ref<HTMLElement | null>(null);

const { video, isStarting } = useVideoSurface({ isFloating: true, slot: slotRef });

// A video that was paused when its page closed, or brought back by a reload, stays out of the
// way until something plays it.
const isShown = ref(isPlaying.value || isStarting.value);

watch(
  () => nowPlaying.value?.instanceId,
  () => {
    isShown.value = nowPlaying.value !== null && !nowPlaying.value.restored;
  },
);

watch(isPlaying, (playing) => {
  if (playing) isShown.value = true;
});

const { floatingStyle, isDragging } = useFloatingPlayer({
  card: cardRef,
  isFloating: () => true,
});

// The window takes the shape of the video, so a phone clip gets no black bars at its sides.
const ratio = ref(LANDSCAPE_RATIO);

const syncRatio = () => {
  const element = video.value;
  if (!element?.videoWidth || !element.videoHeight) return;

  ratio.value = element.videoWidth / element.videoHeight;
};

watch(video, syncRatio, { immediate: true });
useEventListener(video, "loadedmetadata", syncRatio);

const widthClass = computed(() => {
  if (ratio.value < 1) return "w-44 md:w-52";
  return "w-64 md:w-88";
});

const cursorClass = computed(() => {
  if (isDragging.value) return "cursor-grabbing";
  return "cursor-grab";
});

const title = computed(() => activeFile.value?.title ?? activeFile.value?.fileName ?? "Video");
const nextTitle = computed(() => {
  const next = upNextItems.value[0]?.file;
  return next?.title ?? next?.fileName ?? "Next video";
});

const isLoading = computed(() => isStarting.value && autoplayCountdown.value === null);
const showSpinner = computed(() => isLoading.value || (isPlaying.value && engineBuffering.value));

const isPointerOver = ref(false);
const controlsShown = computed(
  () =>
    isPointerOver.value ||
    autoplayCountdown.value !== null ||
    (!isPlaying.value && !isLoading.value),
);

const overlayClass = computed(() => {
  if (controlsShown.value) return "opacity-100";
  return "pointer-events-none opacity-0 has-[:focus-visible]:pointer-events-auto has-[:focus-visible]:opacity-100";
});

const playIcon = computed(() => {
  if (isPlaying.value) return "i-lucide-pause";
  return "i-lucide-play";
});

const playLabel = computed(() => {
  if (isPlaying.value) return "Pause";
  return "Play";
});

const seekTo = (seconds: number) => {
  store.seek(Math.min(duration.value || 0, Math.max(0, seconds)));
};

let isTouch = false;

const onPointerDown = (event: PointerEvent) => {
  isTouch = event.pointerType === "touch";
};

const onPointerEnter = (event: PointerEvent) => {
  if (event.pointerType !== "touch") isPointerOver.value = true;
};

const onPointerLeave = (event: PointerEvent) => {
  if (event.pointerType !== "touch") isPointerOver.value = false;
};

// A click plays or pauses, as on the Videos page. Touch has no hover, so there a tap brings the
// controls up and puts them away.
const onPictureClick = (event: MouseEvent) => {
  if ((event.target as Element).closest("button, input")) return;

  if (isTouch) {
    isPointerOver.value = !isPointerOver.value;
    return;
  }

  store.togglePlay();
};

const openInVideos = () => {
  void router.push({ name: "videos" });
};
</script>

<template>
  <Transition
    appear
    enter-active-class="transition-[opacity,scale] duration-200 ease-out motion-reduce:transition-none"
    enter-from-class="opacity-0 scale-95"
  >
    <section
      v-show="isShown"
      ref="cardRef"
      aria-label="Video mini player"
      class="z-40 touch-none overflow-hidden rounded-2xl border border-white/10 bg-black text-white shadow-2xl select-none"
      :class="[widthClass, cursorClass]"
      :style="{ ...floatingStyle, aspectRatio: ratio }"
      @pointerdown="onPointerDown"
      @pointerenter="onPointerEnter"
      @pointerleave="onPointerLeave"
      @click="onPictureClick"
    >
      <div ref="slotRef" class="h-full w-full" />

      <div
        v-if="showSpinner"
        class="pointer-events-none absolute inset-0 flex items-center justify-center"
      >
        <BlockSpinner :size="28" aria-label="Loading the video" />
      </div>

      <div
        class="absolute inset-0 flex flex-col justify-between bg-black/55 p-2 transition-opacity duration-150 motion-reduce:transition-none"
        :class="overlayClass"
      >
        <div class="flex items-center gap-1">
          <p class="m-0 min-w-0 flex-1 truncate pl-1 text-sm font-medium" :title="title">
            {{ title }}
          </p>
          <button
            type="button"
            :class="BUTTON_CLASS"
            title="Back to Videos"
            aria-label="Back to Videos"
            @click="openInVideos"
          >
            <UIcon name="i-lucide-maximize-2" class="h-4 w-4" />
          </button>
          <button
            type="button"
            :class="BUTTON_CLASS"
            title="Close player"
            aria-label="Close player"
            @click="store.closePlayer()"
          >
            <UIcon name="i-lucide-x" class="h-4 w-4" />
          </button>
        </div>

        <div
          v-if="autoplayCountdown !== null"
          class="flex flex-col items-center gap-2 px-2 text-center"
          role="status"
        >
          <p class="m-0 text-xs text-gray-300 tabular-nums">Up next in {{ autoplayCountdown }}</p>
          <p class="m-0 line-clamp-2 text-sm font-medium">{{ nextTitle }}</p>
          <div class="flex gap-2">
            <UButton
              color="neutral"
              variant="outline"
              size="xs"
              label="Cancel"
              class="bg-transparent text-gray-100 ring-white/30 hover:bg-white/10"
              @click="store.cancelAutoplay()"
            />
            <UButton color="primary" size="xs" label="Play now" @click="store.next()" />
          </div>
        </div>

        <div v-else class="flex flex-col items-center gap-1">
          <p
            v-if="loadError && !isPlaying"
            class="m-0 line-clamp-2 px-2 text-center text-xs text-gray-200"
            role="alert"
          >
            {{ loadError }}
          </p>

          <div v-if="!showSpinner" class="flex items-center gap-2">
            <button
              type="button"
              :class="SEEK_BUTTON_CLASS"
              title="Back 10 seconds"
              aria-label="Back 10 seconds"
              @click="seekTo(currentTime - SEEK_STEP_SECONDS)"
            >
              <UIcon name="i-lucide-rotate-ccw" class="h-5 w-5" />
            </button>
            <button
              type="button"
              class="flex size-12 items-center justify-center rounded-full bg-white/15 text-white transition-colors hover:bg-white/25"
              :title="playLabel"
              :aria-label="playLabel"
              @click="store.togglePlay()"
            >
              <UIcon :name="playIcon" class="icon-solid h-6 w-6" />
            </button>
            <button
              type="button"
              :class="SEEK_BUTTON_CLASS"
              title="Forward 10 seconds"
              aria-label="Forward 10 seconds"
              @click="seekTo(currentTime + SEEK_STEP_SECONDS)"
            >
              <UIcon name="i-lucide-rotate-cw" class="h-5 w-5" />
            </button>
          </div>
        </div>

        <div class="flex items-center gap-1 px-1 text-[11px] text-gray-200 tabular-nums">
          <span>{{ formatPlaybackTime(currentTime) }}</span>
          <VideoSeekBar
            class="min-w-0 flex-1"
            :current-time="currentTime"
            :duration="duration"
            :buffered-end="0"
            @seek="seekTo"
          />
          <span>{{ formatPlaybackTime(duration) }}</span>
        </div>
      </div>
    </section>
  </Transition>
</template>

<style scoped>
button:focus-visible {
  outline: 2px solid var(--ui-primary);
  outline-offset: 2px;
}
</style>
