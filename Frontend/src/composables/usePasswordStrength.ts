import type { ZxcvbnFactory } from "@zxcvbn-ts/core";

import { type MaybeRefOrGetter, computed, onMounted, shallowRef, toValue } from "vue";

import { PASSWORD_STRENGTH_LEVELS, loadPasswordEstimator } from "@/features/password/strength";
import { logger } from "@/utils/logger";

export const usePasswordStrength = (
  password: MaybeRefOrGetter<string>,
  userInputs: MaybeRefOrGetter<string[]> = [],
) => {
  const estimator = shallowRef<ZxcvbnFactory | null>(null);
  const unavailable = shallowRef(false);

  onMounted(async () => {
    try {
      estimator.value = await loadPasswordEstimator();
    } catch (err: unknown) {
      logger.warn("Password strength estimator failed to load:", err);
      unavailable.value = true;
    }
  });

  const result = computed(() => {
    const value = toValue(password);

    if (!value || !estimator.value) return null;

    return estimator.value.check(value, toValue(userInputs));
  });

  const score = computed(() => result.value?.score ?? null);

  const level = computed(() => {
    if (score.value === null) return undefined;

    return PASSWORD_STRENGTH_LEVELS[score.value];
  });

  // The warning names the actual weakness; a suggestion only covers passwords with none.
  const hint = computed(() => {
    const feedback = result.value?.feedback;

    if (!feedback) return null;

    return feedback.warning ?? feedback.suggestions[0] ?? null;
  });

  // The same attacker the score bands assume: a stolen copy of a slow password hash.
  const crackTime = computed(
    () => result.value?.crackTimes.offlineSlowHashingXPerSecond.display ?? null,
  );

  return { crackTime, hint, level, score, unavailable };
};
