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
import LyricsLibraryCard from "@/components/dashboard/integrations/LyricsLibraryCard.vue";
import OpenIncidentBanner from "@/components/dashboard/integrations/OpenIncidentBanner.vue";
import SegmentedControl from "@/components/dashboard/integrations/SegmentedControl.vue";
import WorkerJobCard from "@/components/dashboard/integrations/WorkerJobCard.vue";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { useRollingNow } from "@/composables/useRollingNow";
import { useServiceStatus } from "@/composables/useServiceStatus";
import { useTheme } from "@/composables/useTheme";
import { JobType, ServiceType } from "@/enums";
import {
  DASHBOARD_WINDOWS,
  DASHBOARD_WINDOW_LABELS,
  DASHBOARD_WINDOW_OPTIONS,
  type DashboardWindow,
  bucketStarts,
  windowTotals,
} from "@/features/monitoring/job-dashboard";
import {
  lyricsColors,
  lyricsLibrary,
  lyricsQueue,
  outcomeSeries,
  providerRows,
} from "@/features/monitoring/lyrics-dashboard";
import { lyricsOverview, lyricsTrend } from "@/queries/lyricsStats";
import { formatBucketLabel } from "@/utils/date-formatters";

ChartJS.register(Tooltip, Legend, BarElement, CategoryScale, LinearScale);

const SERVICES = [ServiceType.Lyrics];

const windowChoice = ref<DashboardWindow>("day");
const settings = computed(() => DASHBOARD_WINDOWS[windowChoice.value]);

// Minute ticks move the trailing window forward, which refetches the trend under a new key.
const { now } = useRollingNow();

const windowRange = computed(() => ({
  from: now.value - settings.value.ms,
  to: now.value,
}));

const overview = useQuery(lyricsOverview());
const trend = useQuery(() =>
  lyricsTrend({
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
const trendPoints = computed(() => trend.data.value?.points ?? []);

const lookups = computed(() => ({
  health: healthLoading.value ? null : healthOf(ServiceType.Lyrics),
  loading: overview.isPending.value || trend.data.value === undefined,
  queue: lyricsQueue(statusCounts.value),
  totals: windowTotals(trendPoints.value),
}));

const library = computed(() => lyricsLibrary(statusCounts.value));
const providers = computed(() => providerRows(overview.data.value?.providers ?? []));

const series = computed(() =>
  outcomeSeries(
    trendPoints.value,
    bucketStarts(windowRange.value.from, windowRange.value.to, settings.value.unit),
  ),
);

const chartLoading = computed(() => trend.data.value === undefined);

const chartEmpty = computed(() =>
  [...series.value.found, ...series.value.noMatch, ...series.value.failed].every(
    (count) => count === 0,
  ),
);

const { isDark } = useTheme();

const gridColor = computed(() =>
  isDark.value ? "rgba(255, 255, 255, 0.08)" : "rgba(0, 0, 0, 0.08)",
);
const tickColor = computed(() => (isDark.value ? "#9ca3af" : "#6b7280"));

const chartData = computed<ChartData<"bar">>(() => {
  const colors = lyricsColors(isDark.value);

  return {
    datasets: [
      { backgroundColor: colors.found, borderRadius: 3, data: series.value.found, label: "Found" },
      {
        backgroundColor: colors.noMatch,
        borderRadius: 3,
        data: series.value.noMatch,
        label: "No match",
      },
      {
        backgroundColor: colors.failed,
        borderRadius: 3,
        data: series.value.failed,
        label: "Failed",
      },
    ],
    labels: series.value.starts.map((start) => formatBucketLabel(start, settings.value.unit)),
  };
});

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
    <IntegrationPageHeader title="Lyrics" icon="i-lucide-scroll-text" :services="SERVICES">
      <template #actions>
        <SegmentedControl
          v-model="windowChoice"
          :options="DASHBOARD_WINDOW_OPTIONS"
          label="Time range"
        />
      </template>
    </IntegrationPageHeader>

    <!-- Same frame as the other service dashboards: lookups and the library in the side
         column, the chart and the job list in the wide one. From lg up the page fits the
         screen and the list scrolls inside its panel. -->
    <div class="min-h-0 flex-1 overflow-y-auto lg:overflow-hidden">
      <div
        class="grid grid-cols-1 gap-3 lg:h-full lg:grid-cols-[300px_minmax(0,1fr)] xl:grid-cols-[340px_minmax(0,1fr)]"
      >
        <div class="flex flex-col gap-3 lg:min-h-0 lg:overflow-y-auto">
          <WorkerJobCard
            title="Lookups"
            icon="i-lucide-search"
            :health="lookups.health"
            :queue="lookups.queue"
            :totals="lookups.totals"
            :window-label="DASHBOARD_WINDOW_LABELS[windowChoice]"
            :loading="lookups.loading"
            class="shrink-0"
          />

          <LyricsLibraryCard
            :library="library"
            :providers="providers"
            :loading="overview.isPending.value"
            class="shrink-0"
          />
        </div>

        <div class="flex min-w-0 flex-col gap-3 lg:min-h-0">
          <OpenIncidentBanner :services="SERVICES" />

          <IntegrationPanel
            title="Finished lookups"
            hint="Counted by when the lookup was queued"
            class="shrink-0"
          >
            <ChartFrame
              :loading="chartLoading"
              :empty="chartEmpty"
              empty-title="No lookups finished in this period"
            >
              <Bar :data="chartData" :options="chartOptions" />
            </ChartFrame>
          </IntegrationPanel>

          <!-- Takes the rest of the column and scrolls inside, so any number of failures
               leaves the page height alone. -->
          <JobRecoveryPanel
            :type="JobType.LyricsFetch"
            title="Lyrics jobs"
            class="flex-1 lg:min-h-0"
          />
        </div>
      </div>
    </div>
  </div>
</template>
