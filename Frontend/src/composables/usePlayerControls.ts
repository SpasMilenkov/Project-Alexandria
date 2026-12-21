import { computed, ref } from "vue";

import { usePlayerStore } from "@/stores/stream-player";
import { clamp } from "@/utils/math";

// Kept outside the composable so every player shares it: muting in one and unmuting in another
// returns to the level from before.
const volumeBeforeMute = ref(1);

/** The play, mute and seek controls every player surface shows the same way. */
export const usePlayerControls = () => {
  const store = usePlayerStore();

  const playIcon = computed(() => {
    if (store.isPlaying) return "i-lucide-pause";
    return "i-lucide-play";
  });

  const playLabel = computed(() => {
    if (store.isPlaying) return "Pause";
    return "Play";
  });

  const isMuted = computed(() => store.volume === 0);

  const muteLabel = computed(() => {
    if (isMuted.value) return "Unmute";
    return "Mute";
  });

  const volumeIcon = computed(() => {
    if (isMuted.value) return "i-lucide-volume-x";
    if (store.volume < 0.5) return "i-lucide-volume-1";
    return "i-lucide-volume-2";
  });

  const toggleMute = () => {
    if (isMuted.value) {
      store.setVolume(volumeBeforeMute.value > 0 ? volumeBeforeMute.value : 1);
      return;
    }

    volumeBeforeMute.value = store.volume;
    store.setVolume(0);
  };

  const seekTo = (seconds: number) => {
    store.seek(clamp(seconds, 0, store.duration || 0));
  };

  return { playIcon, playLabel, isMuted, muteLabel, volumeIcon, toggleMute, seekTo };
};
