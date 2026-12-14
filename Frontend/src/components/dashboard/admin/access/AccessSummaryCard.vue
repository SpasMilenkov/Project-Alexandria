<template>
  <section
    class="flex flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    aria-labelledby="access-summary-title"
  >
    <header
      class="flex items-center gap-2 border-b border-gray-200/70 px-4 py-3 sm:px-5 dark:border-gray-700/70"
    >
      <UIcon
        name="i-lucide-list-checks"
        class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
      />
      <h2 id="access-summary-title" class="text-sm font-semibold text-gray-900 dark:text-gray-100">
        Summary
      </h2>
      <span class="ml-auto text-xs text-gray-600 dark:text-gray-400">
        Last {{ overview.windowDays }} days
      </span>
    </header>

    <dl class="divide-y divide-gray-100/50 dark:divide-gray-800/50">
      <div
        v-for="row in rows"
        :key="row.label"
        class="flex items-center gap-3 px-4 py-3 sm:px-5"
        data-access-summary-row
      >
        <UIcon :name="row.icon" class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400" />
        <dt class="min-w-0 flex-1">
          <span class="block text-sm text-gray-900 dark:text-gray-100">{{ row.label }}</span>
          <span class="mt-0.5 block text-xs text-gray-600 dark:text-gray-400">
            {{ row.caption }}
          </span>
        </dt>
        <dd class="shrink-0 text-base font-semibold tabular-nums" :class="row.tone">
          {{ formatNumber(row.value) }}
        </dd>
      </div>
    </dl>
  </section>
</template>

<script setup lang="ts">
import { computed } from "vue";

import type { AccessOverview } from "@/api/adminAudit";

import { failedTrendCaption } from "@/features/audit/access";
import { formatCount, formatNumber } from "@/utils/count";

const { overview } = defineProps<{
  overview: AccessOverview;
}>();

const DEFAULT_TONE = "text-gray-900 dark:text-gray-100";
const WARNING_TONE = "text-amber-600 dark:text-amber-400";
const DANGER_TONE = "text-red-600 dark:text-red-400";

const sessionHolders = computed(
  () => overview.accounts.filter((account) => account.liveSessions > 0).length,
);

// More failures than the window before is worth a glance; fewer or the same is not.
const failedTone = computed(() => {
  if (overview.failedSignIns > overview.failedSignInsPrevious) return WARNING_TONE;

  return DEFAULT_TONE;
});

const lockedTone = computed(() => {
  if (overview.lockedAccounts > 0) return DANGER_TONE;

  return DEFAULT_TONE;
});

const rows = computed(() => [
  {
    caption: `of ${formatCount(overview.totalAccounts, "account")} signed in`,
    icon: "i-lucide-user-check",
    label: "Active accounts",
    tone: DEFAULT_TONE,
    value: overview.activeAccounts,
  },
  {
    caption: `across ${formatCount(sessionHolders.value, "account")}`,
    icon: "i-lucide-monitor",
    label: "Live sessions",
    tone: DEFAULT_TONE,
    value: overview.liveSessions,
  },
  {
    caption: failedTrendCaption(
      overview.failedSignIns,
      overview.failedSignInsPrevious,
      overview.windowDays,
    ),
    icon: "i-lucide-shield-x",
    label: "Failed sign-ins",
    tone: failedTone.value,
    value: overview.failedSignIns,
  },
  {
    caption: "Lockouts still in effect",
    icon: "i-lucide-lock",
    label: "Locked accounts",
    tone: lockedTone.value,
    value: overview.lockedAccounts,
  },
]);
</script>
