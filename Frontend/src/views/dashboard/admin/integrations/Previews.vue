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

import { PREVIEW_JOB_TYPE, type PreviewJobType } from "@/api/previewsStats";
import JobRecoveryPanel from "@/components/dashboard/admin/monitoring/JobRecoveryPanel.vue";
import ChartFrame from "@/components/dashboard/integrations/ChartFrame.vue";
import DocumentTextCoverage from "@/components/dashboard/integrations/DocumentTextCoverage.vue";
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
  percentileTiming,
  queueCounts,
  windowTotals,
} from "@/features/monitoring/job-dashboard";
import { storedSummary, throughputSeries } from "@/features/monitoring/preview-dashboard";
import { previewsJobOverview, previewsJobTrend, previewsOverview } from "@/queries/previewsStats";
import { formatBucketLabel } from "@/utils/date-formatters";

ChartJS.register(Tooltip, Legend, BarElement, CategoryScale, LinearScale);

const SERVICES = [ServiceType.MediaPreviews, ServiceType.DocumentPreviews];

const windowChoice = ref<DashboardWindow>("day");
const settings = computed(() => DASHBOARD_WINDOWS[windowChoice.value]);

// Minute ticks move the trailing window forward, which refetches the trends under a new key.
const { now } = useRollingNow();

const windowRange = computed(() => ({
  from: now.value - settings.value.ms,
  to: now.value,
}));

const trendParams = (type: PreviewJobType) => ({
  bucket: settings.value.bucket,
  from: new Date(windowRange.value.from).toISOString(),
  to: new Date(windowRange.value.to).toISOString(),
  type,
});

const mediaOverview = useQuery(() => previewsJobOverview(PREVIEW_JOB_TYPE.MediaPreview));
const documentOverview = useQuery(() => previewsJobOverview(PREVIEW_JOB_TYPE.DocumentPreview));
const mediaTrend = useQuery(() => previewsJobTrend(trendParams(PREVIEW_JOB_TYPE.MediaPreview)));
const documentTrend = useQuery(() =>
  previewsJobTrend(trendParams(PREVIEW_JOB_TYPE.DocumentPreview)),
);
const stored = useQuery(previewsOverview());

// Queue and stored counts have fixed keys, so they are polled explicitly.
useLiveRefresh(mediaOverview.refetch, 60_000);
useLiveRefresh(documentOverview.refetch, 60_000);
useLiveRefresh(stored.refetch, 60_000);

// The page header already polls service health.
const { healthOf, isLoading: healthLoading } = useServiceStatus({ poll: false });

const workerCards = computed(() => [
  {
    timing: percentileTiming(mediaOverview.data.value?.duration ?? null),
    health: healthLoading.value ? null : healthOf(ServiceType.MediaPreviews),
    icon: "i-lucide-images",
    loading: mediaOverview.isPending.value || mediaTrend.data.value === undefined,
    queue: queueCounts(mediaOverview.data.value?.statusCounts ?? []),
    title: "Media previews",
    totals: windowTotals(mediaTrend.data.value?.failureRate ?? []),
  },
  {
    timing: percentileTiming(documentOverview.data.value?.duration ?? null),
    health: healthLoading.value ? null : healthOf(ServiceType.DocumentPreviews),
    icon: "i-lucide-file-text",
    loading: documentOverview.isPending.value || documentTrend.data.value === undefined,
    queue: queueCounts(documentOverview.data.value?.statusCounts ?? []),
    title: "Document previews",
    totals: windowTotals(documentTrend.data.value?.failureRate ?? []),
  },
]);

const series = computed(() =>
  throughputSeries(
    mediaTrend.data.value?.failureRate ?? [],
    documentTrend.data.value?.failureRate ?? [],
    bucketStarts(windowRange.value.from, windowRange.value.to, settings.value.unit),
  ),
);

const chartLoading = computed(
  () => mediaTrend.data.value === undefined || documentTrend.data.value === undefined,
);

const chartEmpty = computed(() =>
  [...series.value.media, ...series.value.documents, ...series.value.failed].every(
    (count) => count === 0,
  ),
);

const { isDark } = useTheme();

const gridColor = computed(() =>
  isDark.value ? "rgba(255, 255, 255, 0.08)" : "rgba(0, 0, 0, 0.08)",
);
const tickColor = computed(() => (isDark.value ? "#9ca3af" : "#6b7280"));

// Validated as a set for colour-blind and normal separation on light and dark surfaces.
const SERIES_COLORS = computed(() =>
  isDark.value
    ? { documents: "#00a888", failed: "#dc3c3d", media: "#338ced" }
    : { documents: "#00b894", failed: "#dc3c3d", media: "#257de0" },
);

const chartData = computed<ChartData<"bar">>(() => ({
  datasets: [
    {
      backgroundColor: SERIES_COLORS.value.media,
      borderRadius: 3,
      data: series.value.media,
      label: "Media previews",
    },
    {
      backgroundColor: SERIES_COLORS.value.documents,
      borderRadius: 3,
      data: series.value.documents,
      label: "Document previews",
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

const storedLine = computed(() =>
  stored.data.value ? storedSummary(stored.data.value.byKind) : null,
);
</script>

<template>
  <div class="flex h-full w-full flex-1 flex-col gap-3 p-3">
    <IntegrationPageHeader title="Previews" icon="i-lucide-images" :services="SERVICES">
      <template #actions>
        <SegmentedControl
          v-model="windowChoice"
          :options="DASHBOARD_WINDOW_OPTIONS"
          label="Time range"
        />
      </template>
    </IntegrationPageHeader>

    <!-- Same frame as System vitals: a fixed side column for the per-worker state and
         document text, the wide column for the chart and the job lists. From lg up the page
         fits the screen and the lists scroll inside their panels, so both columns end level. -->
    <div class="min-h-0 flex-1 overflow-y-auto lg:overflow-hidden">
      <div
        class="grid grid-cols-1 gap-3 lg:h-full lg:grid-cols-[300px_minmax(0,1fr)] xl:grid-cols-[340px_minmax(0,1fr)]"
      >
        <!-- Scrolls as a whole only on a screen too short for its fixed parts. -->
        <div class="flex flex-col gap-3 lg:min-h-0 lg:overflow-y-auto">
          <WorkerJobCard
            v-for="card in workerCards"
            :key="card.title"
            :title="card.title"
            :icon="card.icon"
            :health="card.health"
            :queue="card.queue"
            :totals="card.totals"
            :timing="card.timing"
            :window-label="DASHBOARD_WINDOW_LABELS[windowChoice]"
            :loading="card.loading"
            class="shrink-0"
          />

          <DocumentTextCoverage class="lg:min-h-48 lg:flex-1" />

          <RouterLink
            v-if="storedLine"
            to="/dashboard/admin/storage"
            class="group flex shrink-0 flex-col gap-3 rounded-[14px] border border-gray-200/70 p-4 frosted-glass glass-surface transition-colors hover:border-gray-300 sm:p-5 dark:border-gray-700/70 dark:hover:border-gray-600"
            data-previews-stored
          >
            <span class="flex items-center gap-2">
              <UIcon
                name="i-lucide-archive"
                class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
              />
              <span class="text-sm font-semibold text-gray-900 dark:text-gray-100">
                Stored previews
              </span>
              <UIcon
                name="i-lucide-chevron-right"
                class="ml-auto h-4 w-4 shrink-0 text-gray-400 transition-colors group-hover:text-gray-600 dark:text-gray-500 dark:group-hover:text-gray-300"
              />
            </span>
            <span>
              <span
                class="block text-xl font-semibold tabular-nums text-gray-900 dark:text-gray-100"
              >
                {{ storedLine.headline }}
              </span>
              <span class="mt-0.5 block text-xs text-gray-600 dark:text-gray-400">
                {{ storedLine.breakdown }}
              </span>
            </span>
          </RouterLink>
        </div>

        <div class="flex min-w-0 flex-col gap-3 lg:min-h-0">
          <OpenIncidentBanner :services="SERVICES" />

          <IntegrationPanel
            title="Finished jobs"
            hint="Failures from both workers stack on top"
            class="shrink-0"
          >
            <ChartFrame
              :loading="chartLoading"
              :empty="chartEmpty"
              empty-title="No previews finished in this period"
            >
              <Bar :data="chartData" :options="chartOptions" />
            </ChartFrame>
          </IntegrationPanel>

          <!-- The lists take the rest of the column and scroll inside, so any number of
               failures leaves the page height alone. -->
          <div
            class="grid flex-1 grid-cols-1 gap-3 lg:min-h-0 lg:grid-rows-2 2xl:grid-cols-2 2xl:grid-rows-1"
          >
            <JobRecoveryPanel
              :type="JobType.MediaPreview"
              title="Media preview jobs"
              class="lg:min-h-0"
            />
            <JobRecoveryPanel
              :type="JobType.DocumentPreview"
              title="Document preview jobs"
              class="lg:min-h-0"
            />
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
