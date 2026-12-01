<template>
  <div>
    <div class="flex" :class="sizing.bars" aria-hidden="true">
      <span
        v-for="segment in PASSWORD_STRENGTH_LEVELS.length"
        :key="segment"
        class="flex-1 rounded-full transition-colors duration-300"
        :class="[sizing.bar, barClass(segment)]"
      />
    </div>

    <div class="flex items-baseline justify-between gap-3" :class="sizing.label">
      <p class="font-medium transition-colors duration-200" :class="labelClass" aria-live="polite">
        {{ label }}
      </p>

      <p
        v-if="password && crackTime"
        class="text-right text-gray-500 dark:text-gray-500"
        title="Estimated for an attacker with a stolen copy, trying about 10,000 guesses a second."
      >
        Time to crack: {{ crackTime }}
      </p>
    </div>

    <p v-if="visibleHint" class="text-gray-600 dark:text-gray-400" :class="sizing.hint">
      {{ visibleHint }}
    </p>
  </div>
</template>

<script setup lang="ts">
import { computed, watch } from "vue";

import { usePasswordStrength } from "@/composables/usePasswordStrength";
import {
  PASSWORD_STRENGTH_LEVELS,
  STRENGTH_IDLE_BAR,
  STRENGTH_IDLE_TEXT,
} from "@/features/password/strength";

const {
  idleLabel = "Enter a password",
  password,
  size = "sm",
  userInputs = [],
} = defineProps<{
  password: string;
  userInputs?: string[];
  size?: "sm" | "md";
  idleLabel?: string;
}>();

const emit = defineEmits<{ "update:score": [score: number | null] }>();

const SIZES = {
  md: { bar: "h-2", bars: "mb-3 gap-1.5", hint: "mt-1.5 text-xs", label: "text-sm" },
  sm: { bar: "h-1.5", bars: "mb-1 gap-1", hint: "mt-0.5 text-xs", label: "text-xs" },
} as const;

// Past "Fair" the advice is optional polish, and showing it reads like a complaint.
const HINT_SCORE_LIMIT = 3;

const { crackTime, hint, level, score, unavailable } = usePasswordStrength(
  () => password,
  () => userInputs,
);

const sizing = computed(() => SIZES[size]);

const label = computed(() => {
  if (!password) return idleLabel;
  if (level.value) return level.value.label;
  if (unavailable.value) return "Strength check unavailable";

  return "Checking strength…";
});

const labelClass = computed(() => level.value?.textColor ?? STRENGTH_IDLE_TEXT);

const visibleHint = computed(() => {
  if (score.value === null || score.value >= HINT_SCORE_LIMIT) return null;

  return hint.value;
});

const barClass = (segment: number) => {
  if (level.value && score.value !== null && segment <= score.value + 1) {
    return level.value.barColor;
  }

  return STRENGTH_IDLE_BAR;
};

watch(score, (value) => emit("update:score", value), { immediate: true });
</script>
