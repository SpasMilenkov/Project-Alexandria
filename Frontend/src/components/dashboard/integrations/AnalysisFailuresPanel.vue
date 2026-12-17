<template>
  <!-- A column, so a page that caps its height hands the rest to the rows, which scroll while
       the header, summary and pager stay put. -->
  <section
    class="flex flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    aria-labelledby="analysis-failures-title"
  >
    <header
      class="flex flex-wrap items-center gap-2 border-b border-gray-200/70 px-5 py-3 dark:border-gray-700/70"
    >
      <UIcon name="i-lucide-file-x" class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400" />
      <h2
        id="analysis-failures-title"
        class="text-sm font-semibold text-gray-900 dark:text-gray-100"
      >
        Failed files
      </h2>
      <InfoHint title="Failed files" icon="i-lucide-file-x">
        Files whose latest analysis failed. With auto-tagging on, the server tries them again later
        and stops after {{ maxAttempts }} failed tries. From then on they wait for a requeue.
      </InfoHint>
      <UBadge v-if="totalCount > 0" color="neutral" variant="subtle" size="sm">
        {{ formatNumber(totalCount) }}
      </UBadge>

      <UButton
        v-if="totalCount > 0"
        class="ml-auto"
        size="xs"
        color="neutral"
        variant="outline"
        icon="i-lucide-rotate-ccw"
        :loading="isRequeueingAll"
        @click="handleRequeueAll()"
      >
        Requeue all
      </UButton>
    </header>

    <div v-if="isPending" class="flex flex-1 items-center justify-center py-14">
      <BlockSpinner :size="24" aria-label="Loading failed files" class="text-gray-500" />
    </div>

    <UAlert
      v-else-if="error && !data"
      color="error"
      variant="subtle"
      icon="i-lucide-circle-alert"
      title="Couldn't load the failed files"
      :description="error.message"
      class="m-4"
    />

    <div
      v-else-if="totalCount === 0"
      class="flex flex-1 flex-col items-center justify-center px-6 py-10 text-center"
    >
      <UIcon name="i-lucide-circle-check" class="h-12 w-12 text-gray-400 dark:text-gray-600" />
      <p class="mt-3 text-sm font-medium text-gray-900 dark:text-gray-100">No failed files</p>
      <p class="mt-1 text-xs text-gray-600 dark:text-gray-400">
        Files that can't be analyzed appear here with the reason.
      </p>
    </div>

    <template v-else>
      <ul
        class="flex flex-wrap gap-x-5 gap-y-1 border-b border-gray-200/70 px-5 py-2.5 text-xs text-gray-600 dark:border-gray-700/70 dark:text-gray-400"
        data-failure-summary
      >
        <li v-for="entry in reasons" :key="entry.reason">
          <span class="font-semibold tabular-nums text-gray-900 dark:text-gray-100">{{
            formatNumber(entry.count)
          }}</span>
          {{ reasonLabel(entry.reason) }}
        </li>
        <li v-if="needsRequeue > 0" class="text-amber-700 dark:text-amber-400">
          <span class="font-semibold tabular-nums">{{ formatNumber(needsRequeue) }}</span>
          {{ pluralize(needsRequeue, "needs", "need") }} a requeue
        </li>
      </ul>

      <ul
        class="min-h-0 flex-1 divide-y divide-gray-100/50 overflow-y-auto dark:divide-gray-800/50"
      >
        <li
          v-for="failure in failures"
          :key="failure.fileId"
          class="flex items-center gap-3 px-5 py-3"
          data-analysis-failure
        >
          <span class="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-red-500/10">
            <UIcon name="i-lucide-circle-alert" class="h-4 w-4 text-red-500" />
          </span>

          <div class="min-w-0 flex-1">
            <p
              class="truncate text-sm text-gray-900 dark:text-gray-100"
              :title="failure.errorDetail ?? undefined"
            >
              {{ reasonDescription(failure.reason) }}
            </p>
            <p class="mt-0.5 text-xs text-gray-600 dark:text-gray-400">
              <span class="font-mono" :title="failure.fileId">{{ shortId(failure.fileId) }}</span>,
              {{ attemptLabel(failure, maxAttempts) }}
            </p>
          </div>

          <span class="shrink-0 text-xs tabular-nums text-gray-600 dark:text-gray-400">
            {{ formatTimeAgo(failure.lastAttemptAt, { style: "narrow" }) }}
          </span>

          <UButton
            size="xs"
            color="neutral"
            variant="outline"
            :aria-label="`Requeue file ${shortId(failure.fileId)}`"
            :loading="pendingJobId === failure.jobId"
            :disabled="pendingJobId !== null && pendingJobId !== failure.jobId"
            @click="handleRequeue(failure)"
          >
            Requeue
          </UButton>
        </li>
      </ul>

      <div
        v-if="totalPages > 1"
        class="flex items-center justify-between gap-2 border-t border-gray-200/70 px-5 py-3 dark:border-gray-700/70"
      >
        <span class="text-xs text-gray-600 dark:text-gray-400">
          Page {{ page }} of {{ totalPages }}
        </span>
        <div class="flex items-center gap-2">
          <UButton size="xs" color="neutral" variant="ghost" :disabled="page <= 1" @click="page--">
            Previous
          </UButton>
          <UButton
            size="xs"
            color="neutral"
            variant="ghost"
            :disabled="page >= totalPages"
            @click="page++"
          >
            Next
          </UButton>
        </div>
      </div>
    </template>
  </section>
</template>

<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref, watch } from "vue";

import type { EnrichmentFailure } from "@/api/audioAnalysis";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { JobType } from "@/enums";
import {
  attemptLabel,
  reasonDescription,
  reasonLabel,
} from "@/features/monitoring/analysis-failures";
import { useRequeueFailedJobs, useRequeueJob } from "@/mutations/jobs";
import { analysisFailures } from "@/queries/audioAnalysis";
import { formatCount, formatNumber, pluralize } from "@/utils/count";
import { formatTimeAgo } from "@/utils/date-formatters";

const PAGE_SIZE = 10;

// The most the server requeues in one call.
const REQUEUE_LIMIT = 500;

const page = ref(1);

const { data, error, isPending, refetch } = useQuery(() =>
  analysisFailures({ page: page.value, pageSize: PAGE_SIZE }),
);

useLiveRefresh(refetch, 30_000);

const failures = computed(() => data.value?.failures.items ?? []);
const totalCount = computed(() => data.value?.failures.totalCount ?? 0);
const totalPages = computed(() => Math.max(data.value?.failures.totalPages ?? 1, 1));
const reasons = computed(() => data.value?.reasons ?? []);
const needsRequeue = computed(() => data.value?.needsRequeueCount ?? 0);
const maxAttempts = computed(() => data.value?.maxAttempts ?? 5);

// Requeued and recovered files leave the list, which can empty the page being shown.
watch(totalPages, (pages) => {
  if (page.value > pages) page.value = pages;
});

const toast = useAppToast("jobs");
const { mutateAsync: requeueJob } = useRequeueJob();
const { mutateAsync: requeueFailed, isLoading: isRequeueingAll } = useRequeueFailedJobs();

const pendingJobId = ref<string | null>(null);

const shortId = (id: string) => id.slice(0, 8).toUpperCase();

const handleRequeue = async (failure: EnrichmentFailure) => {
  pendingJobId.value = failure.jobId;
  try {
    await requeueJob(failure.jobId);
    toast.success(`Requeued file ${shortId(failure.fileId)}`);
  } catch (err) {
    toast.error(`Couldn't requeue file ${shortId(failure.fileId)}`, err, {
      retry: () => handleRequeue(failure),
    });
  } finally {
    pendingJobId.value = null;
  }
};

const handleRequeueAll = async () => {
  try {
    const result = await requeueFailed({
      limit: REQUEUE_LIMIT,
      type: JobType.MetadataEnrichment,
    });
    if (result.requeued === 0) {
      toast.info("No failed files to requeue");
      return;
    }

    toast.success(`Requeued ${formatCount(result.requeued, "file")}`);
  } catch (err) {
    toast.error("Couldn't requeue the failed files", err, { retry: handleRequeueAll });
  }
};
</script>
