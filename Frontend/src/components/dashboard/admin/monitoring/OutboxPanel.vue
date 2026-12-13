<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed } from "vue";

import type { OutboxDeadMessage } from "@/api/outbox";
import type { HealthCheckEntry, HealthStatus } from "@/api/status";

import BlockSpinner from "@/components/common/BlockSpinner.vue";
import InfoHint from "@/components/common/InfoHint.vue";
import { useAppToast } from "@/composables/useAppToast";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { useResendDeadOutboxMessages } from "@/mutations/outbox";
import { outboxSummary } from "@/queries/outbox";
import { formatCount } from "@/utils/count";
import { formatTimeAgo } from "@/utils/date-formatters";

const { check = null } = defineProps<{
  // The relay's live check, so its status sits on the panel rather than in a second card.
  check?: HealthCheckEntry | null;
}>();

const CHECK_BADGES: Record<
  HealthStatus,
  { color: "success" | "warning" | "error"; label: string }
> = {
  Degraded: { color: "warning", label: "Degraded" },
  Healthy: { color: "success", label: "Healthy" },
  Unhealthy: { color: "error", label: "Unhealthy" },
};

const checkBadge = computed(() => (check ? CHECK_BADGES[check.status] : null));

const { data, error, isPending, refetch } = useQuery(() => outboxSummary());

useLiveRefresh(refetch, 30_000);

const pendingCount = computed(() => data.value?.pendingCount ?? 0);
const deadCount = computed(() => data.value?.deadCount ?? 0);
const recentDead = computed<OutboxDeadMessage[]>(() => data.value?.recentDead ?? []);

// An idle relay is the normal case, so it gets one quiet line instead of two zeros.
const isIdle = computed(() => pendingCount.value === 0 && deadCount.value === 0);

const pendingDetail = computed(() => {
  const oldest = data.value?.oldestPendingAt;
  if (!oldest) return "Nothing waiting";
  return `Oldest written ${formatTimeAgo(oldest, { style: "narrow" })}`;
});

const deadDetail = computed(() => {
  if (deadCount.value === 0) return "None refused for good";
  return "Refused too often; resend once the cause is fixed";
});

const deadAge = (message: OutboxDeadMessage): string =>
  formatTimeAgo(message.deadAt, { style: "narrow" });

const errorLabel = (message: OutboxDeadMessage): string => message.lastError ?? "No error recorded";

const toast = useAppToast("monitoring");
const { mutateAsync: resendDead, isLoading: isResending } = useResendDeadOutboxMessages();

const handleResend = async () => {
  try {
    const result = await resendDead();
    if (result.resent === 0) {
      toast.info("No dead messages to resend");
      return;
    }

    toast.success(`Resent ${formatCount(result.resent, "dead message")}`);
  } catch (err) {
    toast.error("Couldn't resend the dead messages", err, { retry: handleResend });
  }
};
</script>

<template>
  <div
    class="rounded-[14px] border border-gray-200/70 dark:border-gray-700/70 frosted-glass glass-surface overflow-hidden"
  >
    <div
      class="px-5 py-3 border-b border-gray-200/70 dark:border-gray-700/70 flex items-center gap-2 flex-wrap"
    >
      <UIcon name="i-lucide-send" class="w-4 h-4 text-gray-600 dark:text-gray-400 shrink-0" />
      <span class="text-sm font-semibold text-gray-900 dark:text-gray-100">Message relay</span>
      <InfoHint
        title="Message relay"
        icon="i-lucide-send"
        guidance="A short wait is normal. Dead messages need a resend once the cause is fixed."
      >
        Work saved for the workers and not yet confirmed by the message broker. Messages the broker
        keeps refusing are marked dead so they can be resent.
      </InfoHint>

      <div class="ml-auto flex items-center gap-2">
        <UButton
          v-if="deadCount > 0"
          size="xs"
          color="neutral"
          variant="outline"
          icon="i-lucide-send"
          :loading="isResending"
          @click="handleResend()"
        >
          Resend dead
        </UButton>

        <UBadge v-if="checkBadge" :color="checkBadge.color" variant="subtle" size="sm">
          {{ checkBadge.label }}
        </UBadge>
      </div>
    </div>

    <p
      v-if="check?.error"
      class="px-5 py-2 border-b border-gray-200/70 dark:border-gray-700/70 text-xs text-red-600 dark:text-red-400"
    >
      {{ check.error }}
    </p>

    <div v-if="isPending" class="flex items-center justify-center py-14">
      <BlockSpinner :size="24" aria-label="Loading the message relay" class="text-gray-500" />
    </div>

    <UAlert
      v-else-if="error && !data"
      color="error"
      variant="subtle"
      icon="i-lucide-circle-alert"
      title="Failed to load the message relay"
      :description="error.message"
      class="m-4"
    />

    <p
      v-else-if="isIdle"
      class="flex items-center gap-2 px-5 py-3 text-sm text-gray-600 dark:text-gray-400"
    >
      <UIcon name="i-lucide-circle-check" class="w-4 h-4 shrink-0 text-gray-500" />
      Nothing waiting, no dead messages
    </p>

    <template v-else>
      <div
        class="grid grid-cols-1 sm:grid-cols-2 divide-y sm:divide-y-0 sm:divide-x divide-gray-100/50 dark:divide-gray-800/50"
        :class="{ 'border-b border-gray-200/70 dark:border-gray-700/70': recentDead.length > 0 }"
      >
        <div class="px-5 py-4">
          <p class="text-xs text-gray-600 dark:text-gray-400">Waiting to send</p>
          <p class="mt-1 text-2xl font-semibold tabular-nums text-gray-900 dark:text-gray-100">
            {{ pendingCount }}
          </p>
          <p class="mt-1 text-xs text-gray-500 dark:text-gray-500">{{ pendingDetail }}</p>
        </div>

        <div class="px-5 py-4">
          <p class="text-xs text-gray-600 dark:text-gray-400">Dead</p>
          <p
            class="mt-1 text-2xl font-semibold tabular-nums"
            :class="
              deadCount > 0 ? 'text-red-600 dark:text-red-400' : 'text-gray-900 dark:text-gray-100'
            "
          >
            {{ deadCount }}
          </p>
          <p class="mt-1 text-xs text-gray-500 dark:text-gray-500">{{ deadDetail }}</p>
        </div>
      </div>

      <div v-if="recentDead.length > 0" class="divide-y divide-gray-100/50 dark:divide-gray-800/50">
        <div
          v-for="message in recentDead"
          :key="message.id"
          class="flex items-center gap-3 px-5 py-3"
        >
          <span class="w-8 h-8 rounded-lg flex items-center justify-center shrink-0 bg-red-500/10">
            <UIcon name="i-lucide-circle-alert" class="w-4 h-4 text-red-500" />
          </span>

          <div class="min-w-0 flex-1">
            <p class="text-sm text-gray-900 dark:text-gray-100 truncate font-mono">
              {{ message.routingKey }}
            </p>
            <p
              class="text-xs text-gray-600 dark:text-gray-400 mt-0.5 truncate"
              :title="errorLabel(message)"
            >
              {{ errorLabel(message) }}
            </p>
          </div>

          <span class="text-xs text-gray-500 dark:text-gray-500 shrink-0 tabular-nums text-right">
            {{ deadAge(message) }}
            <br />
            {{ formatCount(message.attempts, "attempt") }}
          </span>
        </div>
      </div>
    </template>
  </div>
</template>
