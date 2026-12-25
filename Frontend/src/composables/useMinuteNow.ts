import { createSharedComposable, useDocumentVisibility, useTimeoutFn } from "@vueuse/core";
import { shallowRef, watch } from "vue";

const MINUTE_MS = 60_000;

/**
 * The current time, updated as each minute starts. Everything on the page shares one timer, so
 * dates, ages and greetings change together. It rests while the tab is hidden.
 */
export const useMinuteNow = createSharedComposable(() => {
  const now = shallowRef(new Date());
  const visibility = useDocumentVisibility();
  const { start, stop } = useTimeoutFn(
    () => {
      now.value = new Date();
      start();
    },
    () => MINUTE_MS - (Date.now() % MINUTE_MS),
    { immediate: false },
  );

  watch(
    visibility,
    (state) => {
      if (state === "hidden") {
        stop();
        return;
      }

      now.value = new Date();
      start();
    },
    { immediate: true },
  );

  return now;
});
