<template>
  <video ref="videoRef" class="audio-engine-media" playsinline preload="auto" />
  <VideoEngineHost />
  <FloatingVideoPlayer v-if="needsFloatingVideo" />
</template>

<script setup lang="ts">
import { computed, ref } from "vue";

import { usePlayerEngine } from "@/composables/usePlayerEngine";
import { usePlayerStore } from "@/stores/stream-player";

import FloatingVideoPlayer from "./FloatingVideoPlayer.vue";
import VideoEngineHost from "./VideoEngineHost.vue";

const store = usePlayerStore();
const videoRef = ref<HTMLVideoElement | null>(null);

// Single dashboard-owned audio engine. Presentation surfaces (strip, pill,
// card, sheet) consume the player store instead of owning media elements, so
// route and responsive changes never interrupt playback.
usePlayerEngine(videoRef, { mediaKind: "audio" });

// A video can be current (left playing on the Videos page, queued after audio) while no page
// shows it. The floating window carries it until a page does again.
const needsFloatingVideo = computed(
  () =>
    store.nowPlaying !== null &&
    !store.isAudio &&
    store.videoSurfaces === 0 &&
    !store.playerDismissed,
);
</script>

<style scoped>
.audio-engine-media {
  position: absolute;
  width: 1px;
  height: 1px;
  opacity: 0;
  pointer-events: none;
}
</style>
