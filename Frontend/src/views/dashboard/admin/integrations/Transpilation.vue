<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import {
  BarElement,
  CategoryScale,
  type ChartData,
  Chart as ChartJS,
  type ChartOptions,
  Legend,
  LinearScale,
  Tooltip,
} from "chart.js";
import { computed, ref } from "vue";
import { Bar } from "vue-chartjs";

import JobRecoveryPanel from "@/components/dashboard/admin/monitoring/JobRecoveryPanel.vue";
import ChartFrame from "@/components/dashboard/integrations/ChartFrame.vue";
import IntegrationPageHeader from "@/components/dashboard/integrations/IntegrationPageHeader.vue";
import IntegrationPanel from "@/components/dashboard/integrations/IntegrationPanel.vue";
import OpenIncidentBanner from "@/components/dashboard/integrations/OpenIncidentBanner.vue";
import SegmentedControl from "@/components/dashboard/integrations/SegmentedControl.vue";
import WorkerJobCard from "@/components/dashboard/integrations/WorkerJobCard.vue";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { useRollingNow } from "@/composables/useRollingNow";
import { useServiceStatus } from "@/composables/useServiceStatus";
import { useTheme } from "@/composables/useTheme";
import { JobStatus, JobType, ServiceType } from "@/enums";
import {
  DASHBOARD_WINDOWS,
  DASHBOARD_WINDOW_LABELS,
  DASHBOARD_WINDOW_OPTIONS,
  type DashboardWindow,
  bucketStarts,
  finishedSeries,
  percentileTiming,
  queueCounts,
  windowTotals,
} from "@/features/monitoring/job-dashboard";
import { transpilationOverview, transpilationTrend } from "@/queries/transpilationStats";
import { formatNumber } from "@/utils/count";
import { formatBucketLabel } from "@/utils/date-formatters";

ChartJS.register(Tooltip, Legend, BarElement, CategoryScale, LinearScale);

const SERVICES = [ServiceType.Transpilation];

const windowChoice = ref<DashboardWindow>("day");
const settings = computed(() => DASHBOARD_WINDOWS[windowChoice.value]);

// Minute ticks move the trailing window forward, which refetches the trend under a new key.
const { now } = useRollingNow();

const windowRange = computed(() => ({
  from: now.value - settings.value.ms,
  to: now.value,
}));

const overview = useQuery(transpilationOverview());
const trend = useQuery(() =>
  transpilationTrend({
    bucket: settings.value.bucket,
    from: new Date(windowRange.value.from).toISOString(),
    to: new Date(windowRange.value.to).toISOString(),
  }),
);

// Overview counts have a fixed key, so they are polled explicitly.
useLiveRefresh(overview.refetch, 60_000);

// The page header already polls service health.
const { healthOf, isLoading: healthLoading } = useServiceStatus({ poll: false });

const statusCounts = computed(() => overview.data.value?.statusCounts ?? []);
const trendPoints = computed(() => trend.data.value?.failureRate ?? []);

const worker = computed(() => ({
  timing: percentileTiming(overview.data.value?.duration ?? null),
  health: healthLoading.value ? null : healthOf(ServiceType.Transpilation),
  loading: overview.isPending.value || trend.data.value === undefined,
  queue: queueCounts(statusCounts.value),
  totals: windowTotals(trendPoints.value),
}));

// Partial jobs finished with some qualities missing; only the jobs page can requeue those rungs.
const partialCount = computed(
  () => statusCounts.value.find((entry) => entry.status === JobStatus.Partial)?.count ?? 0,
);

const series = computed(() =>
  finishedSeries(
    trendPoints.value,
    bucketStarts(windowRange.value.from, windowRange.value.to, settings.value.unit),
  ),
);

const chartLoading = computed(() => trend.data.value === undefined);

const chartEmpty = computed(() =>
  [...series.value.succeeded, ...series.value.failed].every((count) => count === 0),
);

const { isDark } = useTheme();

const gridColor = computed(() =>
  isDark.value ? "rgba(255, 255, 255, 0.08)" : "rgba(0, 0, 0, 0.08)",
);
const tickColor = computed(() => (isDark.value ? "#9ca3af" : "#6b7280"));

// Validated as a pair for colour-blind and normal separation on light and dark surfaces.
const SERIES_COLORS = computed(() =>
  isDark.value
    ? { failed: "#dc3c3d", finished: "#338ced" }
    : { failed: "#dc3c3d", finished: "#257de0" },
);

const chartData = computed<ChartData<"bar">>(() => ({
  datasets: [
    {
      backgroundColor: SERIES_COLORS.value.finished,
      borderRadius: 3,
      data: series.value.succeeded,
      label: "Finished",
    },
    {
      backgroundColor: SERIES_COLORS.value.failed,
      borderRadius: 3,
      data: series.value.failed,
      label: "Failed",
    },
  ],
  labels: series.value.starts.map((start) => formatBucketLabel(start, settings.value.unit)),
}));

const chartOptions = computed<ChartOptions<"bar">>(() => ({
  maintainAspectRatio: false,
  plugins: {
    legend: { display: true, labels: { color: tickColor.value } },
    tooltip: { intersect: false, mode: "index" as const },
  },
  responsive: true,
  scales: {
    x: {
      grid: { display: false },
      stacked: true,
      ticks: { autoSkip: true, color: tickColor.value, maxRotation: 0 },
    },
    y: {
      beginAtZero: true,
      grid: { color: gridColor.value },
      stacked: true,
      ticks: { color: tickColor.value, precision: 0 },
    },
  },
}));
</script>

<template>
  <div class="flex h-full w-full flex-1 flex-col gap-3 p-3">
    <IntegrationPageHeader
      title="Transpilation"
      icon="i-mdi-file-swap-outline"
      :services="SERVICES"
    >
      <template #actions>
        <SegmentedControl
          v-model="windowChoice"
          :options="DASHBOARD_WINDOW_OPTIONS"
          label="Time range"
        />
      </template>
    </IntegrationPageHeader>

    <!-- Same frame as Previews: the worker's state in the side column, the chart and the job
         list in the wide one. From lg up the page fits the screen and the list scrolls inside
         its panel. -->
    <div class="min-h-0 flex-1 overflow-y-auto lg:overflow-hidden">
      <div
        class="grid grid-cols-1 gap-3 lg:h-full lg:grid-cols-[300px_minmax(0,1fr)] xl:grid-cols-[340px_minmax(0,1fr)]"
      >
        <div class="flex flex-col gap-3 lg:min-h-0 lg:overflow-y-auto">
          <WorkerJobCard
            title="Worker"
            icon="i-lucide-cpu"
            :health="worker.health"
            :queue="worker.queue"
            :totals="worker.totals"
            :timing="worker.timing"
            :window-label="DASHBOARD_WINDOW_LABELS[windowChoice]"
            :loading="worker.loading"
            class="shrink-0"
          />

          <RouterLink
            :to="{ name: 'transpilation-jobs' }"
            class="group flex shrink-0 flex-col gap-3 rounded-[14px] border border-gray-200/70 p-4 frosted-glass glass-surface transition-colors hover:border-gray-300 sm:p-5 dark:border-gray-700/70 dark:hover:border-gray-600"
            data-transpilation-jobs-link
          >
            <span class="flex items-center gap-2">
              <UIcon
                name="i-lucide-list"
                class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
              />
              <span class="text-sm font-semibold text-gray-900 dark:text-gray-100">
                Transcoding jobs
              </span>
              <UIcon
                name="i-lucide-chevron-right"
                class="ml-auto h-4 w-4 shrink-0 text-gray-400 transition-colors group-hover:text-gray-600 dark:text-gray-500 dark:group-hover:text-gray-300"
              />
            </span>
            <span v-if="partialCount > 0" class="block">
              <span
                class="block text-xl font-semibold tabular-nums text-amber-600 dark:text-amber-400"
              >
                {{ formatNumber(partialCount) }} partly converted
              </span>
              <span class="mt-0.5 block text-xs text-gray-600 dark:text-gray-400">
                Some qualities are missing. Requeue them with the qualities to retry.
              </span>
            </span>
            <span v-else class="block text-xs text-gray-600 dark:text-gray-400">
              Every conversion, with filters, and requeue by quality.
            </span>
          </RouterLink>
        </div>

        <div class="flex min-w-0 flex-col gap-3 lg:min-h-0">
          <OpenIncidentBanner :services="SERVICES" />

          <IntegrationPanel title="Finished jobs" hint="Failures stack on top" class="shrink-0">
            <ChartFrame
              :loading="chartLoading"
              :empty="chartEmpty"
              empty-title="No conversions finished in this period"
            >
              <Bar :data="chartData" :options="chartOptions" />
            </ChartFrame>
          </IntegrationPanel>

          <!-- Takes the rest of the column and scrolls inside, so any number of failures
               leaves the page height alone. -->
          <JobRecoveryPanel
            :type="JobType.Transpilation"
            title="Transpilation jobs"
            class="flex-1 lg:min-h-0"
          />
        </div>
      </div>
    </div>
  </div>
</template>
