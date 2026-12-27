import { useEventListener, useTimeoutFn } from "@vueuse/core";
import { storeToRefs } from "pinia";
import { type Ref, computed, ref, watch } from "vue";

import { usePlayerStore } from "@/stores/stream-player";

const LINGER_MS = 800;

/** Whether to show the volume level: while the control is in use, and briefly after a change. */
export const useVolumePopout = (control: Readonly<Ref<HTMLElement | null>>) => {
  const { volume } = storeToRefs(usePlayerStore());

  const isHovered = ref(false);
  const isHeld = ref(false);

  // A finger never hovers, but browsers report one as entering and only leaving on the next tap.
  useEventListener(control, "pointerenter", (event) => {
    isHovered.value = event.pointerType !== "touch";
  });
  useEventListener(control, "pointerleave", () => {
    isHovered.value = false;
  });

  // A drag may wander off the slider while the button is still down.
  useEventListener(control, "pointerdown", () => {
    isHeld.value = true;
  });
  useEventListener(window, ["pointerup", "pointercancel"], (event) => {
    if (!isHeld.value) return;

    isHeld.value = false;

    // Firefox reports leaving only once the pointer moves again after the drag.
    const released = document.elementFromPoint(event.clientX, event.clientY);
    if (!control.value?.contains(released)) isHovered.value = false;
  });

  // A control that goes away under the pointer never reports it leaving.
  watch(control, () => {
    isHovered.value = false;
    isHeld.value = false;
  });

  // The arrow keys change the level with the pointer somewhere else.
  const { isPending: justChanged, start } = useTimeoutFn(() => {}, LINGER_MS, { immediate: false });
  watch(volume, () => start());

  return computed(() => isHovered.value || isHeld.value || justChanged.value);
};
