<template>
  <!-- A column, so a page that caps its height hands the rest to the list, which scrolls.
       Without rows it keeps its own small height. -->
  <section
    class="flex flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    :class="rows.length > 0 ? 'min-h-40' : 'shrink-0'"
    aria-labelledby="stuck-files-title"
  >
    <header class="flex items-center gap-2 px-4 py-3 sm:px-5">
      <UIcon
        name="i-lucide-clock-alert"
        class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
      />
      <h2 id="stuck-files-title" class="text-sm font-semibold text-gray-900 dark:text-gray-100">
        Stuck files
      </h2>
      <InfoHint title="Stuck files" icon="i-lucide-clock-alert">
        Files that have waited in a batch for over 30 minutes (the server's default limit) while
        their model finished no other batch. If the batch times out, they are marked failed.
      </InfoHint>
      <UBadge v-if="rows.length > 0" color="warning" variant="subtle" size="sm" class="ml-auto">
        {{ rows.length }}
      </UBadge>
    </header>

    <div v-if="loading" class="flex justify-center pb-5">
      <BlockSpinner :size="20" aria-label="Loading stuck files" class="text-gray-500" />
    </div>

    <p
      v-else-if="rows.length === 0"
      class="flex items-center gap-2 px-4 pb-4 text-xs text-gray-600 sm:px-5 dark:text-gray-400"
      data-stuck-idle
    >
      <UIcon name="i-lucide-circle-check" class="h-3.5 w-3.5 shrink-0" />
      No stuck files
    </p>

    <ul
      v-else
      class="min-h-0 flex-1 divide-y divide-gray-200/70 overflow-y-auto border-t border-gray-200/70 dark:divide-gray-700/70 dark:border-gray-700/70"
    >
      <li
        v-for="row in rows"
        :key="row.fileId"
        class="flex items-center gap-3 px-4 py-2.5 sm:px-5"
        data-stuck-file
      >
        <span
          class="h-2 w-2 shrink-0 rounded-full"
          :style="{ background: backboneColor(row.backbone, isDark) }"
        />
        <div class="min-w-0 flex-1">
          <p class="font-mono text-sm text-gray-900 dark:text-gray-100">
            {{ shortId(row.fileId) }}
          </p>
          <p class="text-xs text-gray-600 dark:text-gray-400">
            {{ backboneLabel(row.backbone) }}, batch {{ shortId(row.batchId) }}
          </p>
        </div>
        <span class="shrink-0 text-xs text-gray-600 dark:text-gray-400">
          {{ formatTimeAgo(row.createdAt) }}
        </span>
      </li>
    </ul>
  </section>
</template>

<script setup lang="ts">
import type { EnrichmentStuckRow } from "@/api/audioAnalysis";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { useTheme } from "@/composables/useTheme";
import { backboneColor, backboneLabel } from "@/features/monitoring/analysis-dashboard";
import { formatTimeAgo } from "@/utils/date-formatters";

const { rows, loading = false } = defineProps<{
  rows: EnrichmentStuckRow[];
  loading?: boolean;
}>();

const { isDark } = useTheme();

const shortId = (id: string) => id.slice(0, 8).toUpperCase();
</script>
