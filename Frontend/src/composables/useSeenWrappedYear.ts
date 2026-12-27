import { useLocalStorage } from "@vueuse/core";
import { type MaybeRefOrGetter, toValue } from "vue";

// Kept per user, so people sharing a browser each get told about their own Wrapped.
export const useSeenWrappedYear = (userId: MaybeRefOrGetter<string | undefined>) =>
  useLocalStorage(() => `alexandria:wrapped-seen:${toValue(userId) ?? ""}`, 0);
