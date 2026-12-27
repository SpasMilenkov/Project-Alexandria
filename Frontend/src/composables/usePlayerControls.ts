import { computed, ref } from "vue";

import { usePlayerStore } from "@/stores/stream-player";
import { clamp } from "@/utils/math";

// Kept outside the composable so every player shares it: muting in one and unmuting in another
// returns to the level from before.
const volumeBeforeMute = ref(1);

const VOLUME_STEP = 0.05;

// Browsers report anything from about 50 to 120 pixels for one mouse notch, and each notch should
// be one step. Touchpads send many small moves instead, which add up until they make a step.
const WHEEL_STEP_PX = 40;

const toHundredths = (value: number) => Math.round(value * 100) / 100;

/** The play, volume and seek controls every player surface shows the same way. */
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

  const nudgeVolume = (steps: number) => {
    const next = clamp(toHundredths(store.volume + steps * VOLUME_STEP), 0, 1);

    // Stepping down to silence counts as muting, so unmuting returns to the last quiet level.
    if (next === 0 && !isMuted.value) volumeBeforeMute.value = store.volume;

    store.setVolume(next);
  };

  let wheelTravel = 0;

  const onVolumeWheel = (event: WheelEvent) => {
    if (event.ctrlKey || event.deltaY === 0) return;

    event.preventDefault();

    const pixels =
      event.deltaMode === WheelEvent.DOM_DELTA_PIXEL ? event.deltaY : event.deltaY * WHEEL_STEP_PX;

    if (Math.sign(pixels) !== Math.sign(wheelTravel)) wheelTravel = 0;
    wheelTravel += pixels;
    if (Math.abs(wheelTravel) < WHEEL_STEP_PX) return;

    nudgeVolume(wheelTravel < 0 ? 1 : -1);
    wheelTravel = 0;
  };

  const seekTo = (seconds: number) => {
    store.seek(clamp(seconds, 0, store.duration || 0));
  };

  return {
    playIcon,
    playLabel,
    isMuted,
    muteLabel,
    volumeIcon,
    toggleMute,
    nudgeVolume,
    onVolumeWheel,
    seekTo,
  };
};
