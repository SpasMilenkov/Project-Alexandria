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
import { JobType, ServiceType } from "@/enums";
import {
  DASHBOARD_WINDOWS,
  DASHBOARD_WINDOW_LABELS,
  DASHBOARD_WINDOW_OPTIONS,
  type DashboardWindow,
  bucketStarts,
  finishedSeries,
  percentileTiming,
  windowTotals,
} from "@/features/monitoring/job-dashboard";
import { playlistOverview, playlistTrend } from "@/queries/playlistStats";
import { formatBucketLabel } from "@/utils/date-formatters";

ChartJS.register(Tooltip, Legend, BarElement, CategoryScale, LinearScale);

const SERVICES = [ServiceType.Playlist];

const windowChoice = ref<DashboardWindow>("day");
const settings = computed(() => DASHBOARD_WINDOWS[windowChoice.value]);

// Minute ticks move the trailing window forward, which refetches the trend under a new key.
const { now } = useRollingNow();

const windowRange = computed(() => ({
  from: now.value - settings.value.ms,
  to: now.value,
}));

const overview = useQuery(playlistOverview());
const trend = useQuery(() =>
  playlistTrend({
    bucket: settings.value.bucket,
    from: new Date(windowRange.value.from).toISOString(),
    to: new Date(windowRange.value.to).toISOString(),
  }),
);

// The duration figures have a fixed key, so they are polled explicitly.
useLiveRefresh(overview.refetch, 60_000);

// The page header already polls service health.
const { healthOf, isLoading: healthLoading } = useServiceStatus({ poll: false });

const trendPoints = computed(() => trend.data.value?.failureRate ?? []);

// A sync is recorded only once it ends, so there is never a queue to show.
const syncs = computed(() => ({
  health: healthLoading.value ? null : healthOf(ServiceType.Playlist),
  loading: overview.isPending.value || trend.data.value === undefined,
  timing: percentileTiming(overview.data.value?.duration ?? null, {
    many: "syncs",
    one: "sync",
  }),
  totals: windowTotals(trendPoints.value),
}));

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
    <IntegrationPageHeader title="Playlists" icon="i-lucide-list-music" :services="SERVICES">
      <template #actions>
        <SegmentedControl
          v-model="windowChoice"
          :options="DASHBOARD_WINDOW_OPTIONS"
          label="Time range"
        />
      </template>
    </IntegrationPageHeader>

    <!-- Same frame as the other service dashboards. From lg up the page fits the screen and
         the failure list scrolls inside its panel. -->
    <div class="min-h-0 flex-1 overflow-y-auto lg:overflow-hidden">
      <div
        class="grid grid-cols-1 gap-3 lg:h-full lg:grid-cols-[300px_minmax(0,1fr)] xl:grid-cols-[340px_minmax(0,1fr)]"
      >
        <div class="flex flex-col gap-3 lg:min-h-0 lg:overflow-y-auto">
          <WorkerJobCard
            title="Syncs"
            icon="i-lucide-refresh-cw"
            :health="syncs.health"
            :totals="syncs.totals"
            :timing="syncs.timing"
            :window-label="DASHBOARD_WINDOW_LABELS[windowChoice]"
            :loading="syncs.loading"
            class="shrink-0"
          />
        </div>

        <div class="flex min-w-0 flex-col gap-3 lg:min-h-0">
          <OpenIncidentBanner :services="SERVICES" />

          <IntegrationPanel
            title="Sync runs"
            hint="A failed sync goes back to the queue and runs again by itself"
            class="shrink-0"
          >
            <ChartFrame
              :loading="chartLoading"
              :empty="chartEmpty"
              empty-title="No syncs ran in this period"
            >
              <Bar :data="chartData" :options="chartOptions" />
            </ChartFrame>
          </IntegrationPanel>

          <!-- Takes the rest of the column and scrolls inside, so any number of failures
               leaves the page height alone. -->
          <JobRecoveryPanel
            :type="JobType.PlaylistSync"
            title="Failed syncs"
            :requeueable="false"
            class="flex-1 lg:min-h-0"
          />
        </div>
      </div>
    </div>
  </div>
</template>
