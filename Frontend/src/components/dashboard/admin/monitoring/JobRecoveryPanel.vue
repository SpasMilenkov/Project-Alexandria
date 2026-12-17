<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref, watch } from "vue";

import type { AdminJob } from "@/api/jobs";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { JobStatus, type JobType } from "@/enums";
import { useRequeueFailedJobs, useRequeueJob } from "@/mutations/jobs";
import { adminJobs } from "@/queries/jobs";
import { formatCount } from "@/utils/count";
import { formatTimeAgo } from "@/utils/date-formatters";

const {
  type,
  title,
  requeueable = true,
} = defineProps<{
  type: JobType;
  title: string;
  // Off for jobs the server retries on its own, which leaves a read-only list of failures.
  requeueable?: boolean;
}>();

const PAGE_SIZE = 10;

const STATUS_VIEWS = [
  { label: "Failed", value: JobStatus.Failed },
  { label: "Processing", value: JobStatus.Processing },
] as const;

const statusView = ref<JobStatus>(JobStatus.Failed);
const page = ref(1);

watch(
  [statusView, () => type],
  () => {
    page.value = 1;
  },
  { flush: "sync" },
);

const {
  data,
  error,
  isLoading: isFetching,
  refetch,
} = useQuery(() =>
  adminJobs({ page: page.value, pageSize: PAGE_SIZE, status: statusView.value, type }),
);

useLiveRefresh(refetch, 60_000);

// Previous rows stay visible during background refetches; only a view without data spins.
const isLoading = computed(() => data.value === undefined && isFetching.value);

const jobs = computed<AdminJob[]>(() => data.value?.items ?? []);
const totalCount = computed(() => data.value?.totalCount ?? 0);
const totalPages = computed(() => Math.max(data.value?.totalPages ?? 1, 1));

const isFailedView = computed(() => statusView.value === JobStatus.Failed);

const emptyHeading = computed(() => {
  if (isFailedView.value) return "No failed jobs";
  return "Nothing processing";
});

const emptyDescription = computed(() => {
  if (!requeueable) return "Failed runs appear here with their error.";
  if (isFailedView.value) return "Failed jobs that can be retried will appear here.";
  return "Jobs currently being worked on appear here; stalled ones can be requeued.";
});

const ageLabel = (job: AdminJob): string =>
  formatTimeAgo(job.completedAt ?? job.updatedAt ?? job.createdAt, { style: "narrow" });

const errorLabel = (job: AdminJob): string => {
  if (job.errorDetail) return job.errorDetail;
  if (job.status === JobStatus.Processing) return "In progress";
  return "No error recorded";
};

const shortId = (id: string): string => id.slice(0, 8);

const toast = useAppToast("jobs");
const { mutateAsync: requeueJob } = useRequeueJob();
const { mutateAsync: requeueFailed, isLoading: isRequeueingAll } = useRequeueFailedJobs();

const pendingJobId = ref<string | null>(null);

const handleRequeue = async (job: AdminJob) => {
  pendingJobId.value = job.id;
  try {
    await requeueJob(job.id);
    toast.success(`Requeued job ${shortId(job.id)}`);
  } catch (err) {
    toast.error(`Couldn't requeue job ${shortId(job.id)}`, err, {
      retry: () => handleRequeue(job),
    });
  } finally {
    pendingJobId.value = null;
  }
};

const handleRequeueAll = async () => {
  try {
    const result = await requeueFailed({ type });
    if (result.requeued === 0) {
      toast.info("No failed jobs to requeue");
      return;
    }

    toast.success(`Requeued ${formatCount(result.requeued, "failed job")}`);
  } catch (err) {
    toast.error("Couldn't requeue the failed jobs", err, { retry: handleRequeueAll });
  }
};

const prevPage = () => {
  if (page.value > 1) page.value--;
};

const nextPage = () => {
  if (page.value < totalPages.value) page.value++;
};
</script>

<template>
  <!-- A column, so a page that gives the panel a fixed height hands it to the rows, which
       then scroll while the header and pager stay put. -->
  <div
    class="flex flex-col rounded-[14px] border border-gray-200/70 dark:border-gray-700/70 frosted-glass glass-surface overflow-hidden"
  >
    <div
      class="px-5 py-3 border-b border-gray-200/70 dark:border-gray-700/70 flex items-center gap-2 flex-wrap"
    >
      <UIcon name="i-lucide-rotate-ccw" class="w-4 h-4 text-gray-600 dark:text-gray-400 shrink-0" />
      <span class="text-sm font-semibold text-gray-900 dark:text-gray-100">{{ title }}</span>
      <UBadge v-if="data" color="neutral" variant="subtle" size="sm">{{ totalCount }}</UBadge>

      <div v-if="requeueable" class="ml-auto flex items-center gap-2">
        <div class="flex items-center rounded-lg border border-gray-200/70 dark:border-gray-700/70">
          <UButton
            v-for="view in STATUS_VIEWS"
            :key="view.value"
            size="xs"
            :color="statusView === view.value ? 'primary' : 'neutral'"
            :variant="statusView === view.value ? 'soft' : 'ghost'"
            @click="statusView = view.value"
          >
            {{ view.label }}
          </UButton>
        </div>

        <UButton
          v-if="isFailedView && totalCount > 0"
          size="xs"
          color="neutral"
          variant="outline"
          icon="i-lucide-rotate-ccw"
          :loading="isRequeueingAll"
          @click="handleRequeueAll()"
        >
          Requeue all
        </UButton>
      </div>
    </div>

    <div v-if="isLoading" class="flex flex-1 items-center justify-center py-14">
      <BlockSpinner :size="24" aria-label="Loading jobs" class="text-gray-500" />
    </div>

    <UAlert
      v-else-if="error && !data"
      color="error"
      variant="subtle"
      icon="i-lucide-circle-alert"
      title="Failed to load jobs"
      :description="error.message"
      class="m-4"
    />

    <div
      v-else-if="jobs.length === 0"
      class="flex flex-1 flex-col items-center justify-center text-center px-6 py-10"
    >
      <UIcon name="i-lucide-circle-check" class="w-12 h-12 text-gray-400 dark:text-gray-600" />
      <p class="mt-3 text-sm font-medium text-gray-900 dark:text-gray-100">{{ emptyHeading }}</p>
      <p class="mt-1 text-xs text-gray-600 dark:text-gray-400">{{ emptyDescription }}</p>
    </div>

    <template v-else>
      <div
        class="min-h-0 flex-1 overflow-y-auto divide-y divide-gray-100/50 dark:divide-gray-800/50"
      >
        <div v-for="job in jobs" :key="job.id" class="flex items-center gap-3 px-5 py-3">
          <span
            class="w-8 h-8 rounded-lg flex items-center justify-center shrink-0"
            :class="isFailedView ? 'bg-red-500/10' : 'bg-gray-500/10'"
          >
            <UIcon
              :name="isFailedView ? 'i-lucide-circle-alert' : 'i-lucide-history'"
              class="w-4 h-4"
              :class="isFailedView ? 'text-red-500' : 'text-gray-600 dark:text-gray-400'"
            />
          </span>

          <div class="min-w-0 flex-1">
            <p class="text-sm text-gray-900 dark:text-gray-100 truncate" :title="errorLabel(job)">
              {{ errorLabel(job) }}
            </p>
            <p class="text-xs text-gray-600 dark:text-gray-400 mt-0.5">
              {{ shortId(job.id) }}
              <template v-if="requeueable">
                · {{ formatCount(job.retryCount, "retry", "retries") }}
              </template>
            </p>
          </div>

          <span class="text-xs text-gray-600 dark:text-gray-400 shrink-0 tabular-nums">
            {{ ageLabel(job) }}
          </span>

          <UButton
            v-if="requeueable"
            size="xs"
            color="neutral"
            variant="outline"
            :loading="pendingJobId === job.id"
            :disabled="pendingJobId !== null && pendingJobId !== job.id"
            @click="handleRequeue(job)"
          >
            Requeue
          </UButton>
        </div>
      </div>

      <div
        v-if="totalPages > 1"
        class="flex items-center justify-between gap-2 px-5 py-3 border-t border-gray-200/70 dark:border-gray-700/70"
      >
        <span class="text-xs text-gray-600 dark:text-gray-400">
          Page {{ page }} of {{ totalPages }}
        </span>
        <div class="flex items-center gap-2">
          <UButton
            size="xs"
            color="neutral"
            variant="ghost"
            :disabled="page <= 1"
            @click="prevPage()"
          >
            Previous
          </UButton>
          <UButton
            size="xs"
            color="neutral"
            variant="ghost"
            :disabled="page >= totalPages"
            @click="nextPage()"
          >
            Next
          </UButton>
        </div>
      </div>
    </template>
  </div>
</template>
