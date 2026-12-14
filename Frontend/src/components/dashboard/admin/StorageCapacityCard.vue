<template>
  <section
    class="flex flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    aria-labelledby="storage-capacity-title"
  >
    <header
      class="flex items-center gap-2 border-b border-gray-200/70 px-4 py-3 sm:px-5 dark:border-gray-700/70"
    >
      <UIcon name="i-lucide-hard-drive" class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400" />
      <h2
        id="storage-capacity-title"
        class="text-sm font-semibold text-gray-900 dark:text-gray-100"
      >
        Capacity
      </h2>
    </header>

    <dl class="divide-y divide-gray-100/50 dark:divide-gray-800/50">
      <div
        v-for="row in rows"
        :key="row.label"
        class="flex items-center gap-3 px-4 py-3 sm:px-5"
        data-capacity-row
      >
        <dt class="min-w-0 flex-1">
          <span class="block text-sm text-gray-900 dark:text-gray-100">{{ row.label }}</span>
          <span class="mt-0.5 block truncate text-xs text-gray-600 dark:text-gray-400">
            {{ row.caption }}
          </span>
        </dt>
        <dd class="shrink-0 text-base font-semibold tabular-nums text-gray-900 dark:text-gray-100">
          {{ row.value }}
        </dd>
      </div>
    </dl>

    <div
      v-if="assigned"
      class="flex flex-col gap-1.5 border-t border-gray-200/70 px-4 py-3 sm:px-5 dark:border-gray-700/70"
      data-capacity-assigned
    >
      <div class="flex items-center justify-between gap-3 text-xs">
        <span class="text-gray-600 dark:text-gray-400">{{ assigned.label }}</span>
        <span class="font-semibold tabular-nums" :class="assigned.text">
          {{ assigned.percent }}%
        </span>
      </div>
      <div
        class="h-1.5 overflow-hidden rounded-full bg-gray-500/15"
        role="img"
        :aria-label="`${assigned.label}: ${assigned.percent}%`"
      >
        <div
          class="h-full rounded-full"
          :style="{ backgroundColor: assigned.fill, width: `${assigned.width}%` }"
        />
      </div>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed } from "vue";

import type { AdminStorageOverview } from "@/api/status";

import { formatCount } from "@/utils/count";
import { formatBytes } from "@/utils/size";

const { overview } = defineProps<{
  overview: AdminStorageOverview;
}>();

const rows = computed(() => [
  {
    caption: formatCount(overview.capacity.garageNodes.length, "assigned node"),
    label: "Garage capacity",
    value: formatBytes(overview.capacity.garageCapacityBytes),
  },
  {
    caption: `of ${formatBytes(overview.capacity.dataTotalBytes)} reported by Garage`,
    label: "Server disk free",
    value: formatBytes(overview.capacity.dataAvailableBytes),
  },
  {
    caption: `across ${formatCount(overview.totalUsers, "account")}`,
    label: "Assigned quotas",
    value: formatBytes(overview.totalAssignedQuotaBytes),
  },
]);

// The same blue as Files in the breakdown; amber once quotas promise more than Garage holds.
const WITHIN_CAPACITY = {
  fill: "#5B7FA6",
  label: "Quotas assigned of capacity",
  text: "text-gray-900 dark:text-gray-100",
};

const OVER_CAPACITY = {
  fill: "#d69c00",
  label: "Quotas promise more than capacity",
  text: "text-amber-600 dark:text-amber-400",
};

const assigned = computed(() => {
  const capacity = overview.capacity.garageCapacityBytes;

  if (capacity <= 0) return null;

  const percent = Math.round((overview.totalAssignedQuotaBytes / capacity) * 100);
  const tone = percent > 100 ? OVER_CAPACITY : WITHIN_CAPACITY;

  return { ...tone, percent, width: Math.min(percent, 100) };
});
</script>
