<template>
  <section
    class="flex flex-col overflow-hidden rounded-[14px] border border-gray-200/70 frosted-glass glass-surface dark:border-gray-700/70"
    aria-labelledby="document-text-title"
  >
    <header
      class="flex flex-wrap items-center gap-x-3 gap-y-1 border-b border-gray-200/70 px-4 py-3 sm:px-5 dark:border-gray-700/70"
    >
      <UIcon
        name="i-lucide-text-search"
        class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
      />
      <h2 id="document-text-title" class="text-sm font-semibold text-gray-900 dark:text-gray-100">
        Document text
      </h2>
      <InfoHint title="Document text" icon="i-lucide-text-search">
        The document worker reads the words out of each document so search can find it by what it
        says. Scans without a text layer, locked files and empty documents can't be read.
      </InfoHint>

      <UButton
        v-if="failed > 0"
        class="ml-auto"
        size="xs"
        color="neutral"
        variant="outline"
        icon="i-lucide-rotate-ccw"
        :loading="isRetrying"
        @click="handleRetry()"
      >
        Retry all
      </UButton>
    </header>

    <div v-if="isPending" class="flex items-center justify-center py-14">
      <BlockSpinner :size="24" aria-label="Loading document text" class="text-gray-500" />
    </div>

    <UAlert
      v-else-if="error && !data"
      color="error"
      variant="subtle"
      icon="i-lucide-circle-alert"
      title="Couldn't load document text coverage"
      :description="error.message"
      class="m-4"
    />

    <template v-else>
      <div class="flex flex-col gap-3 px-4 py-4 sm:px-5">
        <div
          v-if="coverageTotal > 0"
          class="flex h-2.5 gap-0.5 overflow-hidden rounded-full"
          role="img"
          :aria-label="coverageLabel"
        >
          <span
            v-for="segment in visibleSegments"
            :key="segment.label"
            class="h-full first:rounded-l-full last:rounded-r-full"
            :style="{ backgroundColor: segment.color, flexGrow: segment.count }"
          />
        </div>

        <ul class="flex flex-wrap gap-x-6 gap-y-2">
          <li
            v-for="segment in segments"
            :key="segment.label"
            class="flex items-center gap-2 text-xs"
            data-coverage-segment
          >
            <span
              class="h-2 w-2 shrink-0 rounded-full"
              :style="{ backgroundColor: segment.color }"
            />
            <span class="text-gray-600 dark:text-gray-400">{{ segment.label }}</span>
            <span class="font-semibold tabular-nums text-gray-900 dark:text-gray-100">{{
              formatNumber(segment.count)
            }}</span>
          </li>
        </ul>
      </div>

      <!-- Stacked for a narrow side column; scrolls inside when the page gives it a height. -->
      <div
        class="min-h-0 flex-1 overflow-y-auto divide-y divide-gray-200/70 border-t border-gray-200/70 dark:divide-gray-700/70 dark:border-gray-700/70"
      >
        <div>
          <h3 class="px-4 pt-3 text-xs font-medium text-gray-600 sm:px-5 dark:text-gray-400">
            Recent failures
          </h3>

          <p
            v-if="failures.length === 0"
            class="flex items-center gap-2 px-4 py-3 text-sm text-gray-600 sm:px-5 dark:text-gray-400"
          >
            <UIcon name="i-lucide-circle-check" class="h-4 w-4 shrink-0 text-gray-500" />
            No failures
          </p>

          <ul v-else class="divide-y divide-gray-100/50 dark:divide-gray-800/50">
            <li
              v-for="failure in failures"
              :key="failure.contentObjectId"
              class="flex items-start gap-3 px-4 py-3 sm:px-5"
              data-document-text-failure
            >
              <span
                class="flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-red-500/10"
              >
                <UIcon name="i-lucide-circle-alert" class="w-4 h-4 text-red-500" />
              </span>

              <div class="min-w-0 flex-1">
                <p
                  class="truncate text-sm"
                  :class="
                    failure.fileName
                      ? 'text-gray-900 dark:text-gray-100'
                      : 'italic text-gray-600 dark:text-gray-400'
                  "
                >
                  {{ failureTitle(failure) }}
                </p>
                <p
                  class="mt-0.5 truncate text-xs text-gray-600 dark:text-gray-400"
                  :title="failure.errorDetail ?? undefined"
                >
                  {{ failureDetailLabel(failure) }}
                </p>
                <p class="mt-0.5 text-xs text-gray-500 dark:text-gray-500">
                  {{ failureMeta(failure) }}
                </p>
              </div>

              <span
                v-if="failure.lastAttemptAt"
                class="shrink-0 text-xs tabular-nums text-gray-500 dark:text-gray-500"
              >
                {{ formatTimeAgo(failure.lastAttemptAt, { style: "narrow" }) }}
              </span>
            </li>
          </ul>
        </div>

        <div>
          <h3 class="px-4 pt-3 text-xs font-medium text-gray-600 sm:px-5 dark:text-gray-400">
            Why some can't be searched
          </h3>

          <p
            v-if="reasons.length === 0"
            class="flex items-center gap-2 px-4 py-3 text-sm text-gray-600 sm:px-5 dark:text-gray-400"
          >
            <UIcon name="i-lucide-circle-check" class="h-4 w-4 shrink-0 text-gray-500" />
            Every document read so far has text
          </p>

          <ul v-else class="divide-y divide-gray-100/50 dark:divide-gray-800/50">
            <li
              v-for="reason in reasons"
              :key="reason.status"
              class="flex items-center gap-2 px-4 py-2.5 sm:px-5"
              data-unsearchable-reason
            >
              <UIcon
                :name="reason.icon"
                class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
              />
              <span class="truncate text-sm text-gray-900 dark:text-gray-100">
                {{ reason.label }}
              </span>
              <InfoHint :title="reason.label" :icon="reason.icon">
                {{ reason.description }}
              </InfoHint>

              <span
                class="ml-auto shrink-0 text-sm font-semibold tabular-nums text-gray-900 dark:text-gray-100"
              >
                {{ formatNumber(reason.count) }}
              </span>
            </li>
          </ul>
        </div>
      </div>
    </template>
  </section>
</template>

<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed } from "vue";

import type { DocumentTextFailure } from "@/api/documentTextStats";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { DocumentTextStatus } from "@/enums";
import {
  failureAttemptLabel,
  failureDetailLabel,
  failureTitle,
  failureTypeLabel,
  statusCount,
  unsearchableReasons,
  unsearchableTotal,
} from "@/features/monitoring/document-text-coverage";
import { useRetryFailedDocumentText } from "@/mutations/documentTextStats";
import { documentTextOverview } from "@/queries/documentTextStats";
import { formatCount, formatNumber } from "@/utils/count";
import { formatTimeAgo } from "@/utils/date-formatters";

const { data, error, isPending, refetch } = useQuery(documentTextOverview());

// The sweep works through documents in the background, so the counts are polled.
useLiveRefresh(refetch, 60_000);

const counts = computed(() => data.value?.statusCounts ?? []);
const failures = computed(() => data.value?.recentFailures ?? []);

const searchable = computed(() => statusCount(counts.value, DocumentTextStatus.Extracted));
const waiting = computed(() => data.value?.waitingCount ?? 0);
const failed = computed(() => statusCount(counts.value, DocumentTextStatus.Failed));
const unsearchable = computed(() => unsearchableTotal(counts.value));
const reasons = computed(() => unsearchableReasons(counts.value));

// Checked against light and dark surfaces; the legend's counts carry the lighter two.
const segments = computed(() => [
  { color: "#257de0", count: searchable.value, label: "Searchable" },
  { color: "#84b9f3", count: waiting.value, label: "Waiting" },
  { color: "#dc3c3d", count: failed.value, label: "Failed" },
  { color: "#f2a600", count: unsearchable.value, label: "Can't be searched" },
]);

const visibleSegments = computed(() => segments.value.filter((segment) => segment.count > 0));

const coverageTotal = computed(() =>
  segments.value.reduce((sum, segment) => sum + segment.count, 0),
);

const coverageLabel = computed(() =>
  segments.value.map((segment) => `${segment.label}: ${segment.count}`).join(", "),
);

const failureMeta = (failure: DocumentTextFailure) => {
  const attempts = failureAttemptLabel(failure, data.value?.maxAttempts ?? 0);
  const type = failureTypeLabel(failure);
  return type ? `${type} · ${attempts}` : attempts;
};

const toast = useAppToast("previews");
const { mutateAsync: retryFailed, isLoading: isRetrying } = useRetryFailedDocumentText();

const handleRetry = async () => {
  try {
    const result = await retryFailed();
    if (result.reset === 0) {
      toast.info("No failed documents to retry");
      return;
    }

    toast.success(`Queued ${formatCount(result.reset, "document")} for another try`);
  } catch (err) {
    toast.error("Couldn't queue the failed documents", err, { retry: handleRetry });
  }
};
</script>
