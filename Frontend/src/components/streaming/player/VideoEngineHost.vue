<template>
  <div ref="homeRef" class="video-engine-home" aria-hidden="true" />
</template>

<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch, watchEffect } from "vue";

import { fileApi } from "@/api/file";
import { usePlayerEngine } from "@/composables/usePlayerEngine";
import {
  consumeSurfaceRestart,
  hostSharedVideo,
  surfaceAsksToResume,
} from "@/composables/useSharedVideo";
import { usePlayerStore } from "@/stores/stream-player";

// The dashboard's one video element and its engine. Pages and the floating window borrow the
// element, so a video moves between them without loading again.
const store = usePlayerStore();
const homeRef = ref<HTMLElement | null>(null);

// Created by hand because it leaves this component's own markup.
const element = document.createElement("video");
element.className = "block h-full w-full object-contain";
element.playsInline = true;
element.disablePictureInPicture = true;
element.preload = "auto";

const posterUrl = computed(() => {
  const file = store.activeFile;
  if (!file?.isVideo) return null;

  return fileApi.getThumbnailUrlForVersion(
    file.fileId,
    file.playbackVersionId ?? file.currentVersionId,
    file.coverUpdatedAt,
  );
});

watchEffect(() => {
  if (posterUrl.value) element.poster = posterUrl.value;
  else element.removeAttribute("poster");
});

const engine = usePlayerEngine(shallowRef(element), {
  asksToResume: surfaceAsksToResume,
  consumeRestart: consumeSurfaceRestart,
  getThumbnailUrl: () => posterUrl.value,
  // A closed video would start playing again as soon as it loaded.
  isWanted: () => store.videoSurfaces > 0 || !store.playerDismissed,
  mediaKind: "video",
});

// Coming back to a video that could not be played is worth another try.
watch(
  () => store.videoSurfaces,
  (count, previous) => {
    if (count > previous) engine.retryFailedLoad();
  },
);

let release: (() => void) | null = null;

onMounted(() => {
  if (!homeRef.value) return;

  release = hostSharedVideo({
    element,
    home: homeRef.value,
    autoResumedAt: engine.autoResumedAt,
    isStarting: engine.isStarting,
    resumePrompt: engine.resumePrompt,
    acceptResumePrompt: engine.acceptResumePrompt,
    dismissResumePrompt: engine.dismissResumePrompt,
  });
});

onBeforeUnmount(() => release?.());
</script>

<style scoped>
.video-engine-home {
  position: absolute;
  width: 1px;
  height: 1px;
  opacity: 0;
  pointer-events: none;
}
</style>
