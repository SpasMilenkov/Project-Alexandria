<template>
  <!-- A column, so a page that caps its height hands the rest to the rows, which scroll. -->
  <section
    class="flex flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    aria-labelledby="analysis-batches-title"
  >
    <header
      class="flex items-center gap-2 border-b border-gray-200/70 px-5 py-3 dark:border-gray-700/70"
    >
      <UIcon name="i-lucide-layers" class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400" />
      <h2
        id="analysis-batches-title"
        class="text-sm font-semibold text-gray-900 dark:text-gray-100"
      >
        Recent batches
      </h2>
      <InfoHint title="Recent batches" icon="i-lucide-layers">
        Files go to the analysis worker in batches. These are the latest 20.
      </InfoHint>
    </header>

    <div v-if="loading" class="flex flex-1 items-center justify-center py-14">
      <BlockSpinner :size="24" aria-label="Loading recent batches" class="text-gray-500" />
    </div>

    <div
      v-else-if="batches.length === 0"
      class="flex flex-1 flex-col items-center justify-center px-6 py-10 text-center"
    >
      <UIcon name="i-lucide-layers" class="h-12 w-12 text-gray-400 dark:text-gray-600" />
      <p class="mt-3 text-sm font-medium text-gray-900 dark:text-gray-100">No batches yet</p>
    </div>

    <ul
      v-else
      class="min-h-0 flex-1 divide-y divide-gray-100/50 overflow-y-auto dark:divide-gray-800/50"
    >
      <li
        v-for="batch in batches"
        :key="batch.id"
        class="flex items-center gap-3 px-5 py-3"
        data-analysis-batch
      >
        <span
          class="h-2 w-2 shrink-0 rounded-full"
          :style="{ background: backboneColor(batch.backbone, isDark) }"
        />

        <div class="min-w-0 flex-1">
          <p class="flex items-center gap-2 text-sm text-gray-900 dark:text-gray-100">
            <span class="font-mono">{{ shortId(batch.id) }}</span>
            <span
              class="rounded-full px-2 py-0.5 text-xs font-medium"
              :class="[statusMeta(batch.status).bg, statusMeta(batch.status).text]"
            >
              {{ statusMeta(batch.status).label }}
            </span>
          </p>
          <p class="mt-0.5 text-xs text-gray-600 dark:text-gray-400">
            {{ backboneLabel(batch.backbone) }}, {{ timeLine(batch) }}
            <template v-if="batch.filesFailed > 0">, {{ batch.filesFailed }} failed</template>
          </p>
        </div>

        <div class="flex shrink-0 items-center gap-2">
          <div class="flex h-1 w-12 overflow-hidden rounded-full bg-gray-500/15">
            <div
              class="h-full bg-gray-600 dark:bg-gray-400"
              :style="{ width: share(batch.filesSucceeded, batch) }"
            />
            <div
              class="h-full"
              :style="{ background: FAILED_COLOR, width: share(batch.filesFailed, batch) }"
            />
          </div>
          <span
            class="w-14 text-right text-xs tabular-nums text-gray-600 dark:text-gray-400"
            :title="`${batch.filesSucceeded} of ${formatCount(batch.filesTotal, 'file')} analyzed`"
          >
            {{ batch.filesSucceeded }} / {{ batch.filesTotal }}
          </span>
        </div>
      </li>
    </ul>
  </section>
</template>

<script setup lang="ts">
import type { EnrichmentBatchRow } from "@/api/audioAnalysis";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { useTheme } from "@/composables/useTheme";
import {
  FAILED_COLOR,
  backboneColor,
  backboneLabel,
} from "@/features/monitoring/analysis-dashboard";
import { formatCount } from "@/utils/count";
import { formatTimeAgo } from "@/utils/date-formatters";

const { batches, loading = false } = defineProps<{
  batches: EnrichmentBatchRow[];
  loading?: boolean;
}>();

const { isDark } = useTheme();

const STATUS_META: Record<string, { bg: string; label: string; text: string }> = {
  Completed: {
    bg: "bg-emerald-500/10",
    label: "Completed",
    text: "text-emerald-600 dark:text-emerald-400",
  },
  Dispatched: {
    bg: "bg-amber-500/10",
    label: "In progress",
    text: "text-amber-600 dark:text-amber-400",
  },
  TimedOut: { bg: "bg-red-500/10", label: "Timed out", text: "text-red-600 dark:text-red-400" },
};

const statusMeta = (status: string) =>
  STATUS_META[status] ?? {
    bg: "bg-gray-500/10",
    label: status,
    text: "text-gray-600 dark:text-gray-400",
  };

const shortId = (id: string) => id.slice(0, 8).toUpperCase();

const timeLine = (batch: EnrichmentBatchRow) => {
  if (batch.completedAt) return `finished ${formatTimeAgo(batch.completedAt)}`;

  return `created ${formatTimeAgo(batch.createdAt)}`;
};

const share = (files: number, batch: EnrichmentBatchRow) => {
  if (batch.filesTotal <= 0) return "0%";

  return `${(files / batch.filesTotal) * 100}%`;
};
</script>
