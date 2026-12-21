import { type Ref, computed, onBeforeUnmount, onMounted, shallowRef } from "vue";

import { usePlayerStore } from "@/stores/stream-player";

export interface SharedVideo {
  element: HTMLVideoElement;
  // Where the element waits, still playing, while nothing on screen shows it.
  home: HTMLElement;
  autoResumedAt: Ref<number | null>;
  isStarting: Ref<boolean>;
  resumePrompt: Ref<{ positionSeconds: number } | null>;
  acceptResumePrompt: () => void;
  dismissResumePrompt: () => void;
}

interface VideoSurface {
  slot: HTMLElement;
  asksToResume: boolean;
  consumeRestart: (fileId: string) => boolean;
}

export interface VideoSurfaceOptions {
  slot: Ref<HTMLElement | null>;
  // The floating window only fills in for a page, so it never counts as one.
  isFloating?: boolean;
  // Offer the saved spot instead of continuing from it.
  asksToResume?: boolean;
  // Asked once when a video resumes by itself; true starts the file from the beginning instead.
  consumeRestart?: (fileId: string) => boolean;
}

const shared = shallowRef<SharedVideo | null>(null);
const surfaces = shallowRef<VideoSurface[]>([]);

const currentSurface = () => surfaces.value.at(-1) ?? null;

// Moving the element within one task keeps its buffer and lets it play on. The browser only
// pauses a video that is still out of the document once the task ends.
const placeVideo = () => {
  if (!shared.value) return;

  const { element, home } = shared.value;
  const target = currentSurface()?.slot ?? home;
  if (element.parentElement !== target) target.append(element);
};

export const hostSharedVideo = (video: SharedVideo) => {
  shared.value = video;
  placeVideo();

  return () => {
    if (shared.value !== video) return;

    shared.value = null;
    video.element.remove();
  };
};

export const surfaceAsksToResume = () => currentSurface()?.asksToResume ?? false;

export const consumeSurfaceRestart = (fileId: string) =>
  currentSurface()?.consumeRestart(fileId) ?? false;

/**
 * Shows the dashboard's one video element inside `slot` while the component is mounted. The
 * newest surface has it; when that one goes, the element returns to the one before, or home.
 */
export const useVideoSurface = (options: VideoSurfaceOptions) => {
  const store = usePlayerStore();

  let surface: VideoSurface | null = null;
  let unregister: (() => void) | null = null;

  onMounted(() => {
    if (!options.slot.value) return;

    surface = {
      slot: options.slot.value,
      asksToResume: options.asksToResume ?? false,
      consumeRestart: options.consumeRestart ?? (() => false),
    };
    surfaces.value = [...surfaces.value, surface];
    placeVideo();

    if (!options.isFloating) unregister = store.registerVideoSurface();
  });

  // Before the unmount, while the slot is still in the document.
  onBeforeUnmount(() => {
    surfaces.value = surfaces.value.filter((entry) => entry !== surface);
    placeVideo();
    unregister?.();
  });

  return {
    video: computed(() => shared.value?.element ?? null),
    autoResumedAt: computed(() => shared.value?.autoResumedAt.value ?? null),
    isStarting: computed(() => shared.value?.isStarting.value ?? false),
    resumePrompt: computed(() => shared.value?.resumePrompt.value ?? null),
    acceptResumePrompt: () => shared.value?.acceptResumePrompt(),
    dismissResumePrompt: () => shared.value?.dismissResumePrompt(),
  };
};
