import { useEventListener } from "@vueuse/core";
import { type Ref, ref } from "vue";

import { logger } from "@/utils/logger";

// iPhones can only put the video element itself in fullscreen, through this older method.
type AppleVideoElement = HTMLVideoElement & {
  webkitSupportsFullscreen?: boolean;
  webkitEnterFullscreen?: () => void;
};

type LockableOrientation = ScreenOrientation & {
  lock?: (orientation: "landscape") => Promise<void>;
};

const isTouchDevice = () => window.matchMedia("(pointer: coarse)").matches;

export const useVideoFullscreen = (
  root: Ref<HTMLElement | null>,
  video: Ref<HTMLVideoElement | null>,
) => {
  const isFullscreen = ref(false);

  const lockLandscape = async () => {
    const element = video.value;
    const orientation = screen.orientation as LockableOrientation | undefined;
    if (!element || !orientation?.lock || !isTouchDevice()) return;
    if (element.videoWidth <= element.videoHeight) return;

    try {
      await orientation.lock("landscape");
    } catch (err) {
      logger.debug("The screen could not be locked to landscape", err);
    }
  };

  const enter = async () => {
    if (!document.fullscreenEnabled) {
      const element = video.value as AppleVideoElement | null;
      if (element?.webkitSupportsFullscreen) element.webkitEnterFullscreen?.();
      return;
    }

    try {
      await root.value?.requestFullscreen({ navigationUI: "hide" });
      await lockLandscape();
    } catch (err) {
      logger.warn("The browser refused fullscreen", err);
    }
  };

  const exit = async () => {
    try {
      await document.exitFullscreen();
    } catch (err) {
      logger.warn("The browser could not leave fullscreen", err);
    }
  };

  const toggleFullscreen = () => {
    if (document.fullscreenElement) void exit();
    else void enter();
  };

  useEventListener(document, "fullscreenchange", () => {
    isFullscreen.value = document.fullscreenElement !== null;
  });

  // Turning a phone sideways fills the screen with the video, and turning it back leaves it.
  useEventListener(
    () => screen.orientation,
    "change",
    () => {
      if (!document.fullscreenEnabled || !isTouchDevice()) return;
      if (!video.value?.readyState) return;

      const isLandscape = screen.orientation.type.startsWith("landscape");
      if (isLandscape && !document.fullscreenElement) void enter();
      if (!isLandscape && document.fullscreenElement) void exit();
    },
  );

  return { isFullscreen, toggleFullscreen };
};
