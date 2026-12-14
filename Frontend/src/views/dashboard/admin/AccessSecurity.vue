<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref } from "vue";

import { isAuthError } from "@/api/shuffle";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import GlassEmptyState from "@/components/common/GlassEmptyState.vue";
import AccessAccountsPanel from "@/components/dashboard/admin/access/AccessAccountsPanel.vue";
import AccessNetworksPanel from "@/components/dashboard/admin/access/AccessNetworksPanel.vue";
import AccessSummaryCard from "@/components/dashboard/admin/access/AccessSummaryCard.vue";
import AccessViewTabs from "@/components/dashboard/admin/access/AccessViewTabs.vue";
import FailedSignInsPanel from "@/components/dashboard/admin/access/FailedSignInsPanel.vue";
import SegmentedControl from "@/components/dashboard/integrations/SegmentedControl.vue";
import {
  ACCESS_WINDOW_OPTIONS,
  type AccessWindowDays,
  DEFAULT_ACCESS_WINDOW,
  WIDEST_ACCESS_WINDOW,
} from "@/features/audit/access";
import { adminAccessOverview } from "@/queries/adminAudit";

const windowDays = ref<AccessWindowDays>(DEFAULT_ACCESS_WINDOW);

const networksExpanded = ref(false);

const { data, isPending, error, refetch } = useQuery(() => adminAccessOverview(windowDays.value));

const visibleError = computed(() => {
  if (!error.value || isAuthError(error.value)) return null;

  return error.value;
});
</script>

<template>
  <div class="flex h-full w-full flex-1 flex-col gap-3 p-3">
    <header
      class="flex shrink-0 flex-wrap items-center justify-between gap-3 rounded-xl border border-gray-200/70 px-4 py-3 frosted-glass glass-surface-strong md:px-5 dark:border-gray-700/70"
    >
      <div class="flex min-w-0 items-center gap-2.5">
        <UIcon
          name="i-lucide-shield-check"
          class="h-5 w-5 shrink-0 text-gray-600 dark:text-gray-400"
        />
        <h1 class="truncate text-xl font-semibold text-gray-900 dark:text-gray-100">
          Access & security
        </h1>
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <SegmentedControl
          v-model="windowDays"
          :options="ACCESS_WINDOW_OPTIONS"
          label="Time window"
        />
        <AccessViewTabs />
      </div>
    </header>

    <div v-if="isPending && !data" class="flex justify-center py-24">
      <BlockSpinner :size="24" aria-label="Loading access overview" class="text-gray-500" />
    </div>

    <div v-else-if="visibleError || !data" class="flex py-16">
      <GlassEmptyState
        icon="i-lucide-triangle-alert"
        title="Couldn't load the access overview"
        :description="
          visibleError?.message ?? 'Something went wrong while loading it. Try again in a moment.'
        "
        class="m-auto"
      >
        <UButton color="neutral" variant="outline" class="rounded-full px-5" @click="refetch()">
          Try again
        </UButton>
      </GlassEmptyState>
    </div>

    <!-- Same frame as the service dashboards: the summary and the short lists in the side
         column, the accounts table in the wide one. From lg up the page fits the screen, the
         side column scrolls on its own and a table's rows scroll inside its panel. -->
    <div v-else class="min-h-0 flex-1 overflow-y-auto lg:overflow-hidden">
      <div
        class="grid grid-cols-1 gap-3 lg:h-full lg:grid-cols-[300px_minmax(0,1fr)] xl:grid-cols-[340px_minmax(0,1fr)]"
      >
        <div class="flex flex-col gap-3 lg:min-h-0 lg:overflow-y-auto">
          <AccessSummaryCard :overview="data" class="shrink-0" />

          <FailedSignInsPanel
            :total="data.failedSignIns"
            :reasons="data.failedByReason"
            :sources="data.failedSources"
            :unknown-accounts="data.unknownAccountAttempts"
            :window-days="data.windowDays"
            class="shrink-0"
            @widen="windowDays = WIDEST_ACCESS_WINDOW"
          />

          <AccessNetworksPanel
            v-if="!networksExpanded"
            :networks="data.networks"
            :window-days="data.windowDays"
            class="shrink-0"
            @widen="windowDays = WIDEST_ACCESS_WINDOW"
            @toggle="networksExpanded = true"
          />
        </div>

        <!-- Expanding the networks widget moves it here in place of the accounts table. -->
        <AccessNetworksPanel
          v-if="networksExpanded"
          :networks="data.networks"
          :window-days="data.windowDays"
          expanded
          class="min-w-0 lg:flex lg:min-h-0 lg:flex-col"
          @widen="windowDays = WIDEST_ACCESS_WINDOW"
          @toggle="networksExpanded = false"
        />

        <AccessAccountsPanel
          v-else
          :accounts="data.accounts"
          :window-days="data.windowDays"
          class="min-w-0 lg:flex lg:min-h-0 lg:flex-col"
        />
      </div>
    </div>
  </div>
</template>
