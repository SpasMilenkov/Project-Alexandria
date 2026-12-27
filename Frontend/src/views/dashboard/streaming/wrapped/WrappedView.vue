<template>
  <div class="relative isolate overflow-x-clip" :style="paletteStyle">
    <WrappedBackdrop />

    <main class="mx-auto w-full max-w-[1200px] px-4 py-6 md:px-6 md:py-8">
      <header
        class="mb-6 flex flex-col gap-4 rounded-2xl border border-gray-200/70 p-4 frosted-glass glass-surface-strong md:flex-row md:items-center md:justify-between md:px-6 dark:border-gray-700/70"
      >
        <div>
          <p
            class="text-xs font-semibold tracking-[0.16em] text-gray-600 uppercase dark:text-gray-400"
          >
            {{ month ? "Your month, on record" : "Your year, on record" }}
          </p>

          <h1 class="mt-2 text-3xl font-black tracking-tight text-gray-900 dark:text-gray-100">
            {{ month ? monthLabel : year }} Wrapped
          </h1>

          <div class="mt-2 flex flex-wrap items-center gap-2">
            <p class="text-sm text-gray-600 dark:text-gray-400">{{ periodLabel }}</p>
            <UBadge v-if="isFinal" color="neutral" variant="subtle">Final record</UBadge>
            <UBadge v-else-if="hasDeck" color="neutral" variant="subtle">So far</UBadge>
          </div>
        </div>

        <div
          class="flex shrink-0 flex-wrap items-center gap-2"
          role="group"
          aria-label="Wrapped controls"
        >
          <USelect
            v-if="!month"
            :model-value="year"
            :items="yearOptions"
            class="w-24"
            aria-label="Wrapped year"
            @update:model-value="goToYear"
          />

          <USelect
            v-else
            :model-value="month"
            :items="monthOptions"
            class="w-44"
            aria-label="Wrapped month"
            @update:model-value="goToMonth"
          />

          <WrappedPaletteSwitcher v-if="hasDeck" v-model="palette" />

          <UDropdownMenu :items="moreActions" :content="{ align: 'end' }">
            <UButton
              icon="i-lucide-ellipsis"
              color="neutral"
              variant="ghost"
              aria-label="More Wrapped options"
              :loading="isFetching"
            />
          </UDropdownMenu>

          <div v-if="hasDeck && !month" class="ml-auto md:ml-0">
            <WrappedExportButton
              :key="`${userId}-${month ?? year}`"
              :response="deck!"
              :year="year"
              :palette="palette"
            />
          </div>
        </div>
      </header>

      <div
        v-if="isPending || authWaiting"
        class="flex justify-center py-16"
        role="status"
        aria-label="Building your Wrapped"
      >
        <BlockSpinner :size="32" class="text-gray-400 dark:text-gray-600" />
      </div>
      <div v-else-if="visibleError" class="frosted-glass glass-surface rounded-3xl p-8 text-center">
        <p class="font-semibold text-gray-900 dark:text-gray-100">Could not load your Wrapped</p>

        <p class="mt-2 text-sm text-gray-600 dark:text-gray-400">
          Something went wrong building your recap.
        </p>

        <UButton class="mt-4" variant="outline" color="neutral" @click="refetch()"
          >Try again</UButton
        >
      </div>
      <div
        v-else-if="unsupportedPayload"
        class="frosted-glass glass-surface rounded-3xl p-8 text-center"
      >
        <p class="font-semibold text-gray-900 dark:text-gray-100">This recap uses a newer format</p>

        <p class="mt-2 text-sm text-gray-600 dark:text-gray-400">
          Update the app to view this recap.
        </p>
      </div>
      <div
        v-else-if="!deck?.deck.cards.length"
        class="flex flex-col items-center py-16 text-center"
      >
        <UIcon name="i-lucide-music" class="h-12 w-12 text-gray-400 dark:text-gray-600" />
        <h2 class="mt-4 font-semibold text-gray-900 dark:text-gray-100">{{ emptyState.title }}</h2>

        <p class="mt-2 text-sm text-gray-600 dark:text-gray-400">
          {{ emptyState.description }}
        </p>

        <UButton v-if="month || isLatestYear" class="mt-6" to="/streaming/music" color="primary">{{
          emptyState.actionLabel
        }}</UButton>
        <UButton v-else class="mt-6" color="primary" @click="goToYear(currentYear)">{{
          emptyState.actionLabel
        }}</UButton>
      </div>
      <WrappedExperience
        v-else
        :key="`${userId}-${month ?? year}`"
        :response="deck!"
        :year="year"
        :period-label="month ? monthLabel : undefined"
        :month="month ?? undefined"
        :palette="palette"
      />
    </main>
  </div>
</template>

<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { useIntervalFn, useNow } from "@vueuse/core";
import { computed, watch } from "vue";
import { useRoute, useRouter } from "vue-router";

import { isAuthError } from "@/api/errors";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import WrappedPaletteSwitcher from "@/components/streaming/wrapped/palette/WrappedPaletteSwitcher.vue";
import WrappedBackdrop from "@/components/streaming/wrapped/story/WrappedBackdrop.vue";
import WrappedExperience from "@/components/streaming/wrapped/story/WrappedExperience.vue";
import WrappedExportButton from "@/components/streaming/wrapped/story/WrappedExportButton.vue";
import { useSeenWrappedYear } from "@/composables/useSeenWrappedYear";
import { useWrappedPalette } from "@/composables/useWrappedPalette";
import { HomeRecapPeriod } from "@/enums/home-widget";
import {
  MIN_WRAPPED_YEAR,
  parseWrappedYear,
  wrappedEmptyState,
  yearRange,
} from "@/features/wrapped/display";
import {
  parseWrappedMonth,
  wrappedMonth,
  wrappedMonthLabel,
  wrappedMonthLocation,
  wrappedMonthRange,
} from "@/features/wrapped/month";
import { SUMMARY_KIND_WRAPPED, summaryToWrappedDeck } from "@/features/wrapped/summary";
import { getSummary, getWrapped } from "@/queries/stats";
import { useAuthStore } from "@/stores/auth";
import { formatDayMonth } from "@/utils/date-formatters";

const route = useRoute();
const router = useRouter();
const auth = useAuthStore();
const { palette, paletteStyle } = useWrappedPalette();

const userId = computed(() => auth.user?.user.id);
const seenYear = useSeenWrappedYear(userId);

const now = useNow({ scheduler: (cb) => useIntervalFn(cb, 60_000) });
const currentYear = new Date().getUTCFullYear();
const month = computed(() => parseWrappedMonth(route.query.month, now.value));
const monthLabel = computed(() => (month.value ? wrappedMonthLabel(month.value) : ""));
const monthRange = computed(() => (month.value ? wrappedMonthRange(month.value, now.value) : null));
const monthOptions = computed(() =>
  Array.from({ length: 12 }, (_, offset) => {
    const date = new Date(
      Date.UTC(now.value.getUTCFullYear(), now.value.getUTCMonth() - offset, 1),
    );
    const value = wrappedMonth(HomeRecapPeriod.CurrentMonth, date);

    return { label: wrappedMonthLabel(value), value };
  }),
);

const year = computed(() => {
  if (month.value) return Number(month.value.slice(0, 4));

  return parseWrappedYear(route.params.year, currentYear);
});

const range = computed(() => yearRange(year.value));

const isLatestYear = computed(() => year.value === currentYear);

const yearOptions = Array.from({ length: currentYear - MIN_WRAPPED_YEAR + 1 }, (_, index) => ({
  label: String(currentYear - index),
  value: currentYear - index,
}));

const emptyState = computed(() => {
  if (month.value)
    return {
      title: `No recorded listening in ${monthLabel.value}`,
      description: "There are no recorded Alexandria listening sessions for this month.",
      actionLabel: "Browse music",
    };

  return wrappedEmptyState(year.value, currentYear);
});

// Omit the current end boundary so every refresh resolves a fresh server-side "now".
const annualQuery = useQuery(() => ({
  ...getSummary({
    kind: SUMMARY_KIND_WRAPPED,
    from: range.value.from,
    to: isLatestYear.value ? undefined : range.value.to,
    userId: userId.value,
  }),
  enabled: Boolean(userId.value) && !month.value,
}));

const monthlyQuery = useQuery(() => ({
  ...getWrapped({ userId: userId.value, from: monthRange.value?.from, to: monthRange.value?.to }),
  enabled: Boolean(userId.value) && Boolean(month.value),
}));

const activeQuery = computed(() => (month.value ? monthlyQuery : annualQuery));
const status = computed(() => activeQuery.value.status.value);
const asyncStatus = computed(() => activeQuery.value.asyncStatus.value);
const error = computed(() => activeQuery.value.error.value);
const refetch = () => activeQuery.value.refetch();

const deck = computed(() => {
  if (month.value) return monthlyQuery.data.value;

  return annualQuery.data.value ? summaryToWrappedDeck(annualQuery.data.value) : undefined;
});

const isFinal = computed(() => {
  if (month.value) return Boolean(monthRange.value?.isFinal);

  return Boolean(annualQuery.data.value?.isFinal);
});

const isPending = computed(() => status.value === "pending");

const isFetching = computed(() => asyncStatus.value === "loading");

const authWaiting = computed(() => !userId.value || isAuthError(error.value));

const visibleError = computed(() => error.value && !isAuthError(error.value));

const unsupportedPayload = computed(
  () =>
    !isPending.value &&
    !authWaiting.value &&
    !visibleError.value &&
    annualQuery.data.value &&
    !deck.value,
);

const hasDeck = computed(
  () =>
    !isPending.value &&
    !authWaiting.value &&
    !visibleError.value &&
    !unsupportedPayload.value &&
    Boolean(deck.value?.deck.cards.length),
);

// Opening a finished year from anywhere clears its notice on Listening stats.
watch(
  () => (hasDeck.value && isFinal.value && !month.value ? year.value : null),
  (opened) => {
    if (opened && opened > seenYear.value) seenYear.value = opened;
  },
  { immediate: true },
);

const moreActions = computed(() => [
  {
    label: "Refresh recap",
    icon: "i-lucide-refresh-cw",
    disabled: isFetching.value || authWaiting.value,

    onSelect: () => {
      void refetch();
    },
  },
  ...(month.value
    ? [
        {
          label: "View annual Wrapped",
          icon: "i-lucide-calendar",
          onSelect: () => {
            goToYear(year.value);
          },
        },
      ]
    : []),
]);

const periodLabel = computed(() => {
  if (month.value) return isFinal.value ? "Your month in music" : "Your month in music so far";

  if (!isLatestYear.value)
    return isFinal.value ? "Your final record for this year" : "A chapter from your year in music";

  if (!deck.value?.generatedAt) return "Your soundtrack so far";

  const through = formatDayMonth(deck.value.generatedAt, { timeZone: "UTC" });

  return `Your soundtrack through ${through}`;
});

const goToYear = (next: number) => {
  if (next < MIN_WRAPPED_YEAR || next > currentYear) return;

  void router.push({ name: "wrapped", params: { year: String(next) } });
};

const goToMonth = (next: string) => {
  const parsed = parseWrappedMonth(next, now.value);
  if (!parsed) return;

  void router.push(wrappedMonthLocation(parsed));
};
</script>
