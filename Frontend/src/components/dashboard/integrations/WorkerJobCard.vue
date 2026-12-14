<template>
  <section
    class="flex flex-col gap-4 rounded-[14px] border border-gray-200/70 p-4 frosted-glass glass-surface sm:p-5 dark:border-gray-700/70"
    :aria-label="title"
  >
    <header class="flex items-center gap-2">
      <UIcon :name="icon" class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400" />
      <h2 class="text-sm font-semibold text-gray-900 dark:text-gray-100">{{ title }}</h2>
      <InfoHint v-if="!loading && timing" :title="`${title} timing`" icon="i-lucide-timer">
        {{ timing }}
      </InfoHint>

      <span v-if="health" class="ml-auto flex items-center gap-1.5 text-xs font-medium">
        <span class="h-2 w-2 rounded-full" :class="health.dot" />
        <span :class="health.text">{{ health.label }}</span>
      </span>
    </header>

    <div v-if="loading" class="flex items-center justify-center py-6">
      <BlockSpinner :size="20" :aria-label="`Loading ${title}`" class="text-gray-500" />
    </div>

    <template v-else>
      <!-- Two by two: the card lives in a narrow side column. -->
      <dl class="grid grid-cols-2 gap-x-4 gap-y-3">
        <div v-for="figure in figures" :key="figure.label" data-worker-figure>
          <dt class="text-xs text-gray-600 dark:text-gray-400">{{ figure.label }}</dt>
          <dd class="mt-0.5 text-xl font-semibold tabular-nums" :class="figure.tone">
            {{ figure.value }}
          </dd>
        </div>
      </dl>
    </template>
  </section>
</template>

<script setup lang="ts">
import { computed } from "vue";

import type { QueueCounts, WindowTotals } from "@/features/monitoring/job-dashboard";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { formatNumber } from "@/utils/count";

const {
  title,
  icon,
  health = null,
  queue = null,
  totals,
  timing = null,
  windowLabel,
  loading = false,
} = defineProps<{
  title: string;
  icon: string;
  health?: { label: string; dot: string; text: string } | null;
  // Left out for work recorded only once it ends, which never waits or runs in view.
  queue?: QueueCounts | null;
  totals: WindowTotals;
  // How long jobs take, in a sentence; workers measure it differently, and some not at all.
  timing?: string | null;
  // Names the span the finished and failed counts cover, such as "last 24 hours".
  windowLabel: string;
  loading?: boolean;
}>();

const DEFAULT_TONE = "text-gray-900 dark:text-gray-100";

const queueFigures = computed(() => {
  if (!queue) return [];

  return [
    { label: "Waiting", tone: DEFAULT_TONE, value: formatNumber(queue.waiting) },
    { label: "Running", tone: DEFAULT_TONE, value: formatNumber(queue.running) },
  ];
});

const figures = computed(() => [
  ...queueFigures.value,
  {
    label: `Finished, ${windowLabel}`,
    tone: DEFAULT_TONE,
    value: formatNumber(totals.finished),
  },
  {
    label: `Failed, ${windowLabel}`,
    tone: totals.failed > 0 ? "text-red-600 dark:text-red-400" : DEFAULT_TONE,
    value: formatNumber(totals.failed),
  },
]);
</script>
