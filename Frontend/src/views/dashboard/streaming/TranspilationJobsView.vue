<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref, shallowRef, useTemplateRef, watch } from "vue";

import type { TranspilationJobQuery, TranspilationJobResponse } from "@/api/streaming";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import DateRangeFilter, { type DateRangeValue } from "@/components/common/DateRangeFilter.vue";
import EmptyStatePanel from "@/components/common/EmptyStatePanel.vue";
import GlassEmptyState from "@/components/common/GlassEmptyState.vue";
import HeaderPager from "@/components/common/HeaderPager.vue";
import ConversionRow from "@/components/streaming/conversions/ConversionRow.vue";
import TranspilationJobsGhost from "@/components/streaming/ghosts/TranspilationJobsGhost.vue";
import MediaPolicyHint from "@/components/streaming/overview/MediaPolicyHint.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { useScrollToNewRows } from "@/composables/useScrollToNewRows";
import { JobStatus } from "@/enums/job-status";
import { CONVERSION_COLUMNS, addedBetween, urgentFirst } from "@/features/media/conversions";
import { quoted } from "@/features/toast/format";
import { stopTranspilationJob } from "@/mutations/streaming";
import { getTranspilationJobs } from "@/queries/streaming";
import { formatNumber } from "@/utils/count";

const toast = useAppToast("jobs");

const jobLabel = (job: TranspilationJobResponse) =>
  job.fileName ? `the job for ${quoted(job.fileName)}` : "the job";

const currentPage = ref(1);
const pageSize = ref(50);
const statusFilter = ref<JobStatus | undefined>(undefined);
const isVideoFilter = ref<boolean | undefined>(undefined);
// Shallow because CalendarDate's private fields do not survive deep unwrapping.
const addedRange = shallowRef<DateRangeValue>({});
const addedParams = computed(() => addedBetween(addedRange.value));

const isFiltered = computed(
  () =>
    statusFilter.value !== undefined ||
    isVideoFilter.value !== undefined ||
    addedRange.value.start !== undefined,
);

const query = computed<TranspilationJobQuery>(() => ({
  page: currentPage.value,
  pageSize: pageSize.value,
  status: statusFilter.value,
  isVideo: isVideoFilter.value,
  ...addedParams.value,
}));

const {
  data,
  isPending: isPagePending,
  isPlaceholderData,
  error,
  refetch,
} = useQuery(() => ({
  ...getTranspilationJobs(query.value),
  // An empty page is not kept, or the next filter would look empty too while it loads.
  placeholderData: (prev) => (prev?.items.length ? prev : undefined),
}));

const { mutateAsync: updateJobStatus } = stopTranspilationJob();

const allCountQuery = useQuery(() =>
  getTranspilationJobs({
    page: 1,
    pageSize: 1,
    isVideo: isVideoFilter.value,
    ...addedParams.value,
  }),
);

const useStatusQuery = (status: JobStatus, size: number) =>
  useQuery(() =>
    getTranspilationJobs({
      page: 1,
      pageSize: size,
      status,
      isVideo: isVideoFilter.value,
      ...addedParams.value,
    }),
  );

// The server lists newest first, so an old failure or a long queue would sit pages away. The
// requests that count these jobs also bring the first few back, to list them at the top.
const URGENT_ROWS = 20;

const failedQuery = useStatusQuery(JobStatus.Failed, URGENT_ROWS);
const processingQuery = useStatusQuery(JobStatus.Processing, URGENT_ROWS);
const cancellingQuery = useStatusQuery(JobStatus.CancellationRequested, URGENT_ROWS);
const queuedQuery = useStatusQuery(JobStatus.Queued, URGENT_ROWS);
const readyQuery = useStatusQuery(JobStatus.Ready, 1);
const cancelledQuery = useStatusQuery(JobStatus.Cancelled, 1);

const urgentQueries = [failedQuery, processingQuery, cancellingQuery, queuedQuery];

const refetchCounts = () =>
  Promise.all(
    [allCountQuery, ...urgentQueries, readyQuery, cancelledQuery].map((count) => count.refetch()),
  );

const isRefreshing = ref(false);

const handleRefresh = async () => {
  isRefreshing.value = true;
  try {
    await Promise.all([refetch(), refetchCounts()]);
  } finally {
    isRefreshing.value = false;
  }
};

const selectStatus = (status: JobStatus | undefined) => {
  statusFilter.value = status;
  currentPage.value = 1;
};

const selectMedia = (isVideo: boolean | undefined) => {
  isVideoFilter.value = isVideo;
  currentPage.value = 1;
};

const clearFilters = () => {
  statusFilter.value = undefined;
  isVideoFilter.value = undefined;
  addedRange.value = {};
  currentPage.value = 1;
};

const showsUrgent = computed(() => statusFilter.value === undefined && currentPage.value === 1);

// The page and the urgent rows arrive separately. Until all of them match the new filter, the
// previous list stays whole instead of mixing rows from both.
const isSwitching = computed(
  () =>
    isPlaceholderData.value ||
    (showsUrgent.value && urgentQueries.some((urgent) => urgent.isPlaceholderData.value)),
);

useScrollToNewRows(useTemplateRef("pageTop"), query, isSwitching);

const rows = computed<TranspilationJobResponse[]>((previous) => {
  if (previous && isSwitching.value) return previous;

  const page = data.value?.items ?? [];

  if (!showsUrgent.value) return page;

  return urgentFirst(
    urgentQueries.flatMap((urgent) => urgent.data.value?.items ?? []),
    page,
  );
});

// Waiting for the urgent rows too keeps them from pushing the list down a moment later.
const isPending = computed(
  () =>
    isPagePending.value ||
    (showsUrgent.value && urgentQueries.some((urgent) => urgent.isPending.value)) ||
    // An empty list is not worth keeping, or the next filter would look empty too while it loads.
    (isSwitching.value && rows.value.length === 0),
);

const isEmpty = computed(
  () => !isPending.value && data.value !== undefined && rows.value.length === 0,
);

const LIVE = new Set<JobStatus>([
  JobStatus.Queued,
  JobStatus.Processing,
  JobStatus.CancellationRequested,
]);

const hasLive = computed(() => rows.value.some((job) => LIVE.has(job.status)));

// The counts take seven requests, so they run less often to stay well under the proxy's rate
// limit. Running jobs may only be in their own request, and their progress has to keep moving.
// Idle pages keep a slow refresh to notice newly queued jobs.
useLiveRefresh(refetch, () => (hasLive.value ? 5_000 : 30_000));
useLiveRefresh(
  () => (processingQuery.data.value?.totalCount ? processingQuery.refetch() : undefined),
  5_000,
);
useLiveRefresh(refetchCounts, () => (hasLive.value ? 15_000 : 30_000));

watch(addedRange, () => {
  currentPage.value = 1;
});

const copyError = async (text: string) => {
  try {
    await navigator.clipboard.writeText(text);
    toast.success("Copied the error message", { source: "clipboard" });
  } catch (err) {
    toast.error("Couldn't copy the error message", err, { source: "clipboard" });
  }
};

const actionInProgress = ref<string | null>(null);

const handleCancel = async (job: TranspilationJobResponse) => {
  actionInProgress.value = job.id;
  const targetStatus =
    job.status === JobStatus.Processing ? JobStatus.CancellationRequested : JobStatus.Cancelled;
  try {
    await updateJobStatus({ jobId: job.id, status: targetStatus });
    await refetch();
    if (targetStatus === JobStatus.CancellationRequested) {
      toast.info(
        `Stopping ${jobLabel(job)}`,
        "It stops once the worker finishes its current step.",
      );
    } else {
      toast.info(`Cancelled ${jobLabel(job)}`);
    }
  } catch (err) {
    toast.error(`Couldn't cancel ${jobLabel(job)}`, err, { retry: () => handleCancel(job) });
  } finally {
    actionInProgress.value = null;
  }
};

const handleConvert = async (job: TranspilationJobResponse, qualities?: number[]) => {
  actionInProgress.value = job.id;
  try {
    await updateJobStatus({
      jobId: job.id,
      status: JobStatus.Queued,
      audioRungs: job.isVideo ? undefined : qualities,
      videoRungs: job.isVideo ? qualities : undefined,
    });
    await refetch();
    toast.success(`Put ${jobLabel(job)} back in the queue`);
  } catch (err) {
    toast.error(`Couldn't restart ${jobLabel(job)}`, err);
  } finally {
    actionInProgress.value = null;
  }
};

interface StatusFilter {
  label: string;
  value: JobStatus | undefined;
  count: number | undefined;
}

// A status with nothing in it is only worth a button while it is the one being shown.
const statusFilters = computed(() => {
  const filters: StatusFilter[] = [
    { label: "All", value: undefined, count: allCountQuery.data.value?.totalCount },
    { label: "Failed", value: JobStatus.Failed, count: failedQuery.data.value?.totalCount },
    {
      label: "Converting",
      value: JobStatus.Processing,
      count: processingQuery.data.value?.totalCount,
    },
    { label: "Waiting", value: JobStatus.Queued, count: queuedQuery.data.value?.totalCount },
    { label: "Ready", value: JobStatus.Ready, count: readyQuery.data.value?.totalCount },
    {
      label: "Cancelled",
      value: JobStatus.Cancelled,
      count: cancelledQuery.data.value?.totalCount,
    },
  ];

  return filters.filter(
    ({ count, value }) => value === undefined || value === statusFilter.value || Boolean(count),
  );
});

const statusFilterClass = ({ value }: StatusFilter) => {
  if (value === statusFilter.value) return "bg-primary/10 text-primary";
  if (value === JobStatus.Failed)
    return "text-red-600 hover:bg-black/[0.05] dark:text-red-400 dark:hover:bg-white/[0.07]";

  return "text-gray-600 hover:bg-black/[0.05] dark:text-gray-400 dark:hover:bg-white/[0.07]";
};

const mediaFilterOptions = [
  { label: "All", value: undefined },
  { label: "Music", value: false },
  { label: "Video", value: true },
];

const HEADER_CARD =
  "rounded-xl border border-gray-200/70 px-4 py-2 frosted-glass glass-surface-strong dark:border-gray-700/70";
</script>

<template>
  <div ref="pageTop" class="@container flex min-h-full w-full flex-col gap-3 p-3">
    <!-- The filters take several lines on a phone, so there only the title row stays pinned and
         they scroll away in a card of their own. With enough room it is all one pinned card. -->
    <header
      :class="HEADER_CARD"
      class="contents items-center gap-x-4 gap-y-2 @5xl:sticky @5xl:top-0 @5xl:z-10 @5xl:grid @5xl:grid-cols-[minmax(0,1fr)_auto] @min-[88rem]:grid-cols-[auto_minmax(0,1fr)_auto_auto]"
    >
      <div
        :class="HEADER_CARD"
        class="sticky top-0 z-10 flex flex-wrap items-center gap-x-4 @5xl:contents"
      >
        <h1 class="m-0 flex-1 text-lg font-semibold text-gray-900 dark:text-gray-100">
          Conversions
        </h1>

        <div class="ms-auto flex items-center gap-2 justify-self-end @min-[88rem]:order-last">
          <UTooltip text="Refresh">
            <UButton
              icon="i-lucide-refresh-cw"
              color="neutral"
              variant="ghost"
              size="sm"
              class="justify-center"
              aria-label="Refresh"
              :loading="isRefreshing"
              :disabled="isPending"
              @click="handleRefresh"
            />
          </UTooltip>

          <HeaderPager
            v-model:page="currentPage"
            :total="data?.totalCount ?? 0"
            :page-size="pageSize"
            label="Conversion pages"
          />
        </div>
      </div>

      <div
        v-if="isPending || rows.length > 0 || (data && isFiltered)"
        :class="HEADER_CARD"
        class="flex flex-wrap items-center gap-x-4 gap-y-2 @5xl:contents"
      >
        <div class="flex grow flex-wrap items-center gap-1" role="group" aria-label="Status">
          <button
            v-for="filter in statusFilters"
            :key="filter.label"
            type="button"
            class="inline-flex h-8 items-center gap-1.5 whitespace-nowrap rounded-lg px-2.5 text-xs font-medium transition-colors"
            :class="statusFilterClass(filter)"
            :aria-pressed="statusFilter === filter.value"
            @click="selectStatus(filter.value)"
          >
            {{ filter.label }}
            <span v-if="filter.count !== undefined" class="font-semibold tabular-nums">
              {{ formatNumber(filter.count) }}
            </span>
          </button>
        </div>

        <div class="flex flex-wrap items-center gap-x-4 gap-y-2 justify-self-end">
          <div
            class="inline-flex h-8 items-center gap-0.5 rounded-lg border border-gray-200/70 px-0.5 dark:border-gray-700/70"
            role="group"
            aria-label="Media type"
          >
            <button
              v-for="opt in mediaFilterOptions"
              :key="opt.label"
              type="button"
              class="inline-flex h-6 items-center whitespace-nowrap rounded-md px-2.5 text-xs font-medium transition-colors"
              :class="
                isVideoFilter === opt.value
                  ? 'bg-primary text-white'
                  : 'text-gray-600 hover:bg-black/[0.05] dark:text-gray-400 dark:hover:bg-white/[0.07]'
              "
              :aria-pressed="isVideoFilter === opt.value"
              @click="selectMedia(opt.value)"
            >
              {{ opt.label }}
            </button>
          </div>

          <DateRangeFilter
            v-model="addedRange"
            label="Added"
            icon="i-lucide-calendar-range"
            size="sm"
          />
        </div>
      </div>
    </header>

    <section
      class="@container overflow-hidden rounded-xl border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
      :class="{ 'flex flex-1 flex-col': isEmpty }"
      aria-label="Conversions"
    >
      <div v-if="isPending" class="flex items-center justify-center py-20">
        <BlockSpinner :size="24" class="text-gray-600 dark:text-gray-400" />
      </div>

      <!-- A failed background refresh keeps the rows that are already on screen. -->
      <div
        v-else-if="error && !data"
        class="flex flex-col items-center gap-3 px-4 py-20 text-center"
      >
        <UIcon name="i-lucide-circle-alert" class="w-12 h-12 text-red-400" />
        <p class="m-0 text-sm font-medium text-gray-900 dark:text-gray-100">
          Could not load conversions
        </p>
        <p class="m-0 text-xs text-gray-600 dark:text-gray-400">
          The server did not respond. Check the connection and try again.
        </p>
        <UButton
          icon="i-lucide-refresh-cw"
          color="neutral"
          variant="outline"
          size="sm"
          :loading="isRefreshing"
          @click="handleRefresh"
        >
          Try again
        </UButton>
      </div>

      <EmptyStatePanel v-else-if="isEmpty" :panel="false">
        <template #ghost>
          <TranspilationJobsGhost />
        </template>

        <GlassEmptyState
          v-if="isFiltered"
          icon="i-lucide-filter"
          title="No conversions match these filters"
          description="Try different filters."
          class="m-auto"
        >
          <UButton
            color="neutral"
            variant="outline"
            class="rounded-full px-5"
            @click="clearFilters"
          >
            Clear filters
          </UButton>
        </GlassEmptyState>

        <GlassEmptyState v-else icon="i-lucide-cog" title="No conversions yet" class="m-auto">
          <template #description>
            Audio and video files uploaded to a folder with a <MediaPolicyHint /> are converted for
            streaming. Each conversion shows up here with its progress.
          </template>

          <UButton to="/dashboard" color="primary" class="rounded-full px-5">Open files</UButton>
        </GlassEmptyState>
      </EmptyStatePanel>

      <template v-else>
        <div
          class="hidden items-center gap-x-6 border-b border-gray-200/70 px-4 py-2.5 text-xs font-semibold text-gray-600 @5xl:grid dark:border-gray-700/70 dark:text-gray-400"
          :class="CONVERSION_COLUMNS"
          aria-hidden="true"
        >
          <span>File</span>
          <span>Qualities</span>
          <span>Status</span>
          <span>Took</span>
          <span>Added</span>
        </div>

        <ul class="m-0 list-none divide-y divide-gray-200/70 p-0 dark:divide-gray-700/70">
          <ConversionRow
            v-for="job in rows"
            :key="job.id"
            :job="job"
            :busy="actionInProgress === job.id"
            @cancel="handleCancel(job)"
            @convert="(qualities) => handleConvert(job, qualities)"
            @copy-error="copyError"
          />
        </ul>
      </template>
    </section>
  </div>
</template>
