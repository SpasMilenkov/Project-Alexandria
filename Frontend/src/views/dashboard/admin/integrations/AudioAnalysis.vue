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
import AnalysisBatchesPanel from "@/components/dashboard/integrations/AnalysisBatchesPanel.vue";
import ChartFrame from "@/components/dashboard/integrations/ChartFrame.vue";
import IntegrationPageHeader from "@/components/dashboard/integrations/IntegrationPageHeader.vue";
import IntegrationPanel from "@/components/dashboard/integrations/IntegrationPanel.vue";
import OpenIncidentBanner from "@/components/dashboard/integrations/OpenIncidentBanner.vue";
import SegmentedControl from "@/components/dashboard/integrations/SegmentedControl.vue";
import StuckFilesCard from "@/components/dashboard/integrations/StuckFilesCard.vue";
import WorkerJobCard from "@/components/dashboard/integrations/WorkerJobCard.vue";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { useRollingNow } from "@/composables/useRollingNow";
import { useTheme } from "@/composables/useTheme";
import { JobType, ServiceType } from "@/enums";
import {
  FAILED_COLOR,
  activeBackbones,
  analysisTiming,
  backboneColor,
  backboneLabel,
  backbonePoints,
  backboneQueue,
} from "@/features/monitoring/analysis-dashboard";
import {
  DASHBOARD_WINDOWS,
  DASHBOARD_WINDOW_LABELS,
  DASHBOARD_WINDOW_OPTIONS,
  type DashboardWindow,
  bucketStarts,
  finishedSeries,
  windowTotals,
} from "@/features/monitoring/job-dashboard";
import { batches, duration, failureRate, queueDepth, stuck } from "@/queries/audioAnalysis";
import { formatBucketLabel } from "@/utils/date-formatters";

ChartJS.register(Tooltip, Legend, BarElement, CategoryScale, LinearScale);

const SERVICES = [ServiceType.MediaMetadata];

const windowChoice = ref<DashboardWindow>("day");
const settings = computed(() => DASHBOARD_WINDOWS[windowChoice.value]);

// Minute ticks move the trailing window forward, which refetches the trend under a new key.
const { now } = useRollingNow();

const windowRange = computed(() => ({
  from: now.value - settings.value.ms,
  to: now.value,
}));

const queue = useQuery(queueDepth());
const stuckFiles = useQuery(stuck());
const durations = useQuery(duration());
const recent = useQuery(() => batches(20));
const failures = useQuery(() =>
  failureRate({
    bucket: settings.value.unit,
    from: new Date(windowRange.value.from).toISOString(),
    to: new Date(windowRange.value.to).toISOString(),
  }),
);

// These have fixed keys, so they are polled explicitly.
useLiveRefresh(() => {
  queue.refetch();
  stuckFiles.refetch();
  recent.refetch();
}, 30_000);
useLiveRefresh(durations.refetch, 60_000);

const failurePoints = computed(() => failures.data.value ?? []);

const backbones = computed(() =>
  activeBackbones(
    queue.data.value ?? [],
    failurePoints.value,
    durations.data.value ?? [],
    recent.data.value ?? [],
  ),
);

const cardsLoading = computed(
  () => queue.isPending.value || durations.isPending.value || failures.data.value === undefined,
);

const modelCards = computed(() =>
  backbones.value.map((backbone) => ({
    backbone,
    queue: backboneQueue(queue.data.value ?? [], backbone),
    timing: analysisTiming(durations.data.value?.find((row) => row.backbone === backbone)),
    title: backboneLabel(backbone),
    totals: windowTotals(backbonePoints(failurePoints.value, backbone)),
  })),
);

const starts = computed(() =>
  bucketStarts(windowRange.value.from, windowRange.value.to, settings.value.unit),
);

const seriesByBackbone = computed(() =>
  backbones.value.map((backbone) => ({
    backbone,
    series: finishedSeries(backbonePoints(failurePoints.value, backbone), starts.value),
  })),
);

// Failures from every model share one red segment on top.
const failedSeries = computed(() =>
  starts.value.map((_, index) =>
    seriesByBackbone.value.reduce((sum, entry) => sum + entry.series.failed[index], 0),
  ),
);

const chartLoading = computed(() => failures.data.value === undefined);
const chartEmpty = computed(() => failurePoints.value.every((point) => point.total === 0));

const { isDark } = useTheme();

const gridColor = computed(() =>
  isDark.value ? "rgba(255, 255, 255, 0.08)" : "rgba(0, 0, 0, 0.08)",
);
const tickColor = computed(() => (isDark.value ? "#9ca3af" : "#6b7280"));

const chartData = computed<ChartData<"bar">>(() => ({
  datasets: [
    ...seriesByBackbone.value.map((entry) => ({
      backgroundColor: backboneColor(entry.backbone, isDark.value),
      borderRadius: 3,
      data: entry.series.succeeded,
      label: backboneLabel(entry.backbone),
    })),
    {
      backgroundColor: FAILED_COLOR,
      borderRadius: 3,
      data: failedSeries.value,
      label: "Failed",
    },
  ],
  labels: starts.value.map((start) => formatBucketLabel(start, settings.value.unit)),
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
    <IntegrationPageHeader title="Audio analysis" icon="i-lucide-audio-lines" :services="SERVICES">
      <template #actions>
        <SegmentedControl
          v-model="windowChoice"
          :options="DASHBOARD_WINDOW_OPTIONS"
          label="Time range"
        />
      </template>
    </IntegrationPageHeader>

    <!-- Same frame as the other service dashboards: per-model state and stuck files in the
         side column, the chart and the lists in the wide one. From lg up the page fits the
         screen and the lists scroll inside their panels. -->
    <div class="min-h-0 flex-1 overflow-y-auto lg:overflow-hidden">
      <div
        class="grid grid-cols-1 gap-3 lg:h-full lg:grid-cols-[300px_minmax(0,1fr)] xl:grid-cols-[340px_minmax(0,1fr)]"
      >
        <div class="flex flex-col gap-3 lg:min-h-0 lg:overflow-y-auto">
          <WorkerJobCard
            v-if="cardsLoading"
            title="Audio model"
            icon="i-lucide-audio-lines"
            :queue="{ running: 0, waiting: 0 }"
            :totals="{ failed: 0, finished: 0 }"
            timing=""
            :window-label="DASHBOARD_WINDOW_LABELS[windowChoice]"
            loading
            class="shrink-0"
          />

          <template v-else>
            <WorkerJobCard
              v-for="card in modelCards"
              :key="card.backbone"
              :title="card.title"
              icon="i-lucide-audio-lines"
              :queue="card.queue"
              :totals="card.totals"
              :timing="card.timing"
              :window-label="DASHBOARD_WINDOW_LABELS[windowChoice]"
              class="shrink-0"
            />

            <p
              v-if="modelCards.length === 0"
              class="flex shrink-0 items-start gap-2 rounded-[14px] border border-gray-200/70 p-4 text-xs text-gray-600 frosted-glass glass-surface sm:p-5 dark:border-gray-700/70 dark:text-gray-400"
              data-no-audio-model
            >
              <UIcon name="i-lucide-audio-lines" class="mt-px h-3.5 w-3.5 shrink-0" />
              No audio model has run yet. The model is chosen in the automation settings.
            </p>
          </template>

          <StuckFilesCard
            :rows="stuckFiles.data.value ?? []"
            :loading="stuckFiles.isPending.value"
          />
        </div>

        <div class="flex min-w-0 flex-col gap-3 lg:min-h-0">
          <OpenIncidentBanner :services="SERVICES" />

          <IntegrationPanel
            title="Finished analyses"
            hint="Failures from every model stack on top"
            class="shrink-0"
          >
            <ChartFrame
              :loading="chartLoading"
              :empty="chartEmpty"
              empty-title="No analyses finished in this period"
            >
              <Bar :data="chartData" :options="chartOptions" />
            </ChartFrame>
          </IntegrationPanel>

          <!-- The lists take the rest of the column and scroll inside, so any number of rows
               leaves the page height alone. -->
          <div
            class="grid flex-1 grid-cols-1 gap-3 lg:min-h-0 lg:grid-rows-2 2xl:grid-cols-2 2xl:grid-rows-1"
          >
            <AnalysisBatchesPanel
              :batches="recent.data.value ?? []"
              :loading="recent.isPending.value"
              class="lg:min-h-0"
            />
            <JobRecoveryPanel
              :type="JobType.MetadataEnrichment"
              title="Enrichment jobs"
              class="lg:min-h-0"
            />
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
