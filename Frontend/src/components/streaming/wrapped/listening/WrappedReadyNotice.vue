<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { useIntervalFn, useNow } from "@vueuse/core";
import { computed } from "vue";

import { useSeenWrappedYear } from "@/composables/useSeenWrappedYear";
import { newWrappedYear } from "@/features/wrapped/listening/recaps";
import { SUMMARY_KIND_WRAPPED } from "@/features/wrapped/summary";
import { listSummaries } from "@/queries/stats";
import { useAuthStore } from "@/stores/auth";

const auth = useAuthStore();

const userId = computed(() => auth.user?.user.id);
const seenYear = useSeenWrappedYear(userId);
const now = useNow({ scheduler: (cb) => useIntervalFn(cb, 60_000) });

// Shares its cache entry with the annual section further down the page.
const { data } = useQuery(() =>
  listSummaries({ kind: SUMMARY_KIND_WRAPPED, userId: userId.value }),
);

const year = computed(() => newWrappedYear(data.value ?? [], now.value, seenYear.value));

const dismiss = () => {
  if (year.value) seenYear.value = year.value;
};
</script>

<template>
  <section
    v-if="year"
    aria-label="New Wrapped"
    class="frosted-glass glass-surface-strong flex items-center gap-3 rounded-[14px] border border-gray-200/70 p-3 sm:gap-4 sm:px-5 dark:border-gray-700/70"
  >
    <UIcon name="i-lucide-gift" class="size-6 shrink-0 text-primary" />

    <div class="min-w-0 flex-1">
      <p class="font-semibold text-gray-900 dark:text-gray-100">Your {{ year }} Wrapped is ready</p>
      <p class="hidden text-sm text-gray-600 sm:block dark:text-gray-400">
        See your whole year in music.
      </p>
    </div>

    <UButton :to="`/stats/wrapped/${year}`" color="primary" class="shrink-0 rounded-full px-4"
      >Open</UButton
    >

    <UButton
      icon="i-lucide-x"
      color="neutral"
      variant="ghost"
      class="shrink-0"
      aria-label="Dismiss"
      @click="dismiss"
    />
  </section>
</template>
