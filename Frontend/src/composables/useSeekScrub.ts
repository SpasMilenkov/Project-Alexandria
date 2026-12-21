import { type MaybeRefOrGetter, computed, onBeforeUnmount, ref, toValue, watch } from "vue";

// The reported time lags a seek by a timeupdate or two, so the bar holds the target until the
// player catches up instead of snapping back to where it was.
const SEEK_SETTLE_SECONDS = 1.5;
const SEEK_SETTLE_TIMEOUT_MS = 2000;

interface SeekScrubOptions {
  currentTime: MaybeRefOrGetter<number>;
  seek: (seconds: number) => void;
}

/**
 * How every seek bar behaves: dragging only moves the bar, and the player seeks once, where the
 * bar is let go. Each seek restarts buffering, so seeking on every step of a drag stutters.
 */
export const useSeekScrub = (options: SeekScrubOptions) => {
  const scrubSeconds = ref<number | null>(null);
  const pendingSeconds = ref<number | null>(null);
  let pendingTimer: ReturnType<typeof setTimeout> | null = null;

  const clearPending = () => {
    if (pendingTimer !== null) clearTimeout(pendingTimer);
    pendingTimer = null;
    pendingSeconds.value = null;
  };

  watch(
    () => toValue(options.currentTime),
    (time) => {
      if (pendingSeconds.value === null) return;
      if (Math.abs(time - pendingSeconds.value) <= SEEK_SETTLE_SECONDS) clearPending();
    },
  );

  onBeforeUnmount(clearPending);

  const shownSeconds = computed(
    () => scrubSeconds.value ?? pendingSeconds.value ?? toValue(options.currentTime),
  );

  const scrub = (seconds: number) => {
    if (Number.isFinite(seconds)) scrubSeconds.value = seconds;
  };

  const release = () => {
    const target = scrubSeconds.value;
    if (target === null) return;

    clearPending();
    pendingSeconds.value = target;
    pendingTimer = setTimeout(clearPending, SEEK_SETTLE_TIMEOUT_MS);

    scrubSeconds.value = null;
    options.seek(target);
  };

  // A range input reports each step of a drag as input, and the drop as change.
  const onRangeInput = (event: Event) => {
    if (event.target instanceof HTMLInputElement) scrub(event.target.valueAsNumber);
  };

  return { shownSeconds, scrub, release, onRangeInput, onRangeChange: release };
};
