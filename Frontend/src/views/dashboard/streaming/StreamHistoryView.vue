<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref, useTemplateRef } from "vue";

import type { StreamHistoryQuery } from "@/api/streaming";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import EmptyStatePanel from "@/components/common/EmptyStatePanel.vue";
import GlassEmptyState from "@/components/common/GlassEmptyState.vue";
import HeaderPager from "@/components/common/HeaderPager.vue";
import StreamHistoryGhost from "@/components/streaming/ghosts/StreamHistoryGhost.vue";
import HistoryRow from "@/components/streaming/history/HistoryRow.vue";
import { usePlayHistoryEntry } from "@/composables/usePlayHistoryEntry";
import { useScrollToNewRows } from "@/composables/useScrollToNewRows";
import { groupByDay } from "@/features/media/overview";
import { getHistory } from "@/queries/streaming";
import { formatCount, formatNumber } from "@/utils/count";

const PAGE_SIZE = 50;

const currentPage = ref(1);
const qualifiedFilter = ref<boolean | undefined>(undefined);

const query = computed<StreamHistoryQuery>(() => ({
  qualified: qualifiedFilter.value,
  page: currentPage.value,
  pageSize: PAGE_SIZE,
}));

const { data, error, isLoading, isPending, isPlaceholderData, refetch } = useQuery(() =>
  getHistory(query.value),
);

useScrollToNewRows(useTemplateRef("pageTop"), query, isPlaceholderData);

const { play, startingId } = usePlayHistoryEntry();

const FILTERS: { label: string; value: boolean | undefined }[] = [
  { label: "All", value: undefined },
  { label: "Played", value: true },
  { label: "Brief listens", value: false },
];

const setFilter = (value: boolean | undefined) => {
  qualifiedFilter.value = value;
  currentPage.value = 1;
};

const filterClass = (value: boolean | undefined) => {
  if (value === qualifiedFilter.value) return "bg-primary/10 text-primary";

  return "text-gray-600 hover:bg-black/[0.05] dark:text-gray-400 dark:hover:bg-white/[0.07]";
};

const totalCount = computed(() => data.value?.totalCount ?? 0);
const totalPages = computed(() => data.value?.totalPages ?? 1);

const groups = computed(() => groupByDay(data.value?.items ?? []));
const isEmpty = computed(() => data.value !== undefined && groups.value.length === 0);

const countText = computed(() => {
  if (totalPages.value <= 1) return formatCount(totalCount.value, "entry", "entries");

  const start = (currentPage.value - 1) * PAGE_SIZE + 1;
  const end = Math.min(currentPage.value * PAGE_SIZE, totalCount.value);

  return `${formatNumber(start)} to ${formatNumber(end)} of ${formatNumber(totalCount.value)}`;
});

const emptyTitle = computed(() => {
  if (qualifiedFilter.value === true) return "Nothing played yet";
  if (qualifiedFilter.value === false) return "No brief listens";

  return "No history yet";
});
</script>

<template>
  <div ref="pageTop" class="@container flex min-h-full w-full flex-col gap-3 p-3">
    <header
      class="sticky top-0 z-10 flex flex-wrap items-center gap-x-4 gap-y-2 rounded-xl border border-gray-200/70 px-4 py-2 frosted-glass glass-surface-strong dark:border-gray-700/70"
    >
      <h1 class="m-0 flex-1 text-lg font-semibold text-gray-900 @3xl:flex-none dark:text-gray-100">
        Playback history
      </h1>

      <div
        class="order-last flex w-full items-center gap-1 @3xl:order-none @3xl:w-auto @3xl:flex-1"
        role="group"
        aria-label="Show"
      >
        <button
          v-for="filter in FILTERS"
          :key="filter.label"
          type="button"
          class="inline-flex h-8 items-center whitespace-nowrap rounded-lg px-2.5 text-xs font-medium transition-colors"
          :class="filterClass(filter.value)"
          :aria-pressed="qualifiedFilter === filter.value"
          @click="setFilter(filter.value)"
        >
          {{ filter.label }}
        </button>
      </div>

      <span
        v-if="totalCount > 0"
        class="whitespace-nowrap text-xs tabular-nums text-gray-600 dark:text-gray-400"
        :class="{ 'hidden @4xl:inline': totalPages > 1 }"
      >
        {{ countText }}
      </span>

      <HeaderPager
        v-model:page="currentPage"
        :total="totalCount"
        :page-size="PAGE_SIZE"
        label="History pages"
      />
    </header>

    <section
      class="@container overflow-hidden rounded-xl border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
      :class="{ 'flex flex-1 flex-col': isEmpty }"
      aria-label="Playback history"
    >
      <div v-if="isPending" class="flex items-center justify-center py-20">
        <BlockSpinner
          :size="24"
          class="text-gray-600 dark:text-gray-400"
          aria-label="Loading history"
        />
      </div>

      <!-- A failed background refresh keeps the rows that are already on screen. -->
      <div v-else-if="error && !data" class="flex py-16">
        <GlassEmptyState
          icon="i-lucide-circle-alert"
          title="Couldn't load history"
          description="Something went wrong while loading your history. Try again in a moment."
          class="m-auto"
        >
          <UButton
            color="neutral"
            variant="outline"
            class="rounded-full px-5"
            :loading="isLoading"
            @click="refetch()"
          >
            Try again
          </UButton>
        </GlassEmptyState>
      </div>

      <EmptyStatePanel v-else-if="isEmpty" :panel="false">
        <template #ghost>
          <StreamHistoryGhost />
        </template>

        <GlassEmptyState
          icon="i-lucide-history"
          :title="emptyTitle"
          description="Things you play will show up here so you can pick up where you left off."
          class="m-auto"
        >
          <UButton
            v-if="qualifiedFilter !== undefined"
            color="neutral"
            variant="outline"
            class="rounded-full px-5"
            @click="setFilter(undefined)"
          >
            Show all
          </UButton>

          <UButton v-else to="/media" color="neutral" variant="outline" class="rounded-full px-5">
            Browse media
          </UButton>
        </GlassEmptyState>
      </EmptyStatePanel>

      <div v-else class="divide-y divide-gray-200/70 dark:divide-gray-700/70">
        <div v-for="group in groups" :key="group.label">
          <h2
            class="m-0 border-b border-gray-200/70 bg-gray-500/5 px-4 py-1.5 text-xs font-semibold text-gray-600 dark:border-gray-700/70 dark:text-gray-400"
          >
            {{ group.label }}
          </h2>

          <ul class="m-0 list-none divide-y divide-gray-200/70 p-0 dark:divide-gray-700/70">
            <HistoryRow
              v-for="entry in group.items"
              :key="entry.id"
              :entry="entry"
              :is-starting="startingId === entry.id"
              @play="play(entry)"
            />
          </ul>
        </div>
      </div>
    </section>
  </div>
</template>
