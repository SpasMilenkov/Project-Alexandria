<template>
  <div v-if="banners.length > 0" class="flex flex-col gap-2">
    <div
      v-for="banner in banners"
      :key="banner.id"
      class="flex flex-wrap items-center gap-3 rounded-[14px] border px-4 py-3 sm:px-5"
      :class="banner.tone.box"
      data-open-incident
    >
      <UIcon :name="banner.tone.icon" class="h-5 w-5 shrink-0" :class="banner.tone.text" />

      <div class="min-w-0 flex-1">
        <p class="text-sm font-medium text-gray-900 dark:text-gray-100">{{ banner.title }}</p>
        <p class="mt-0.5 text-xs text-gray-600 dark:text-gray-400">{{ banner.detail }}</p>
      </div>

      <UButton
        :to="banner.to"
        size="xs"
        color="neutral"
        variant="outline"
        trailing-icon="i-lucide-chevron-right"
      >
        View incident
      </UButton>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed } from "vue";

import type { OperationalEvent } from "@/api/monitoring";

import { useServiceStatus } from "@/composables/useServiceStatus";
import { OperationalEventSeverity, type ServiceType } from "@/enums";
import { EVENT_CODE_LABELS, SERVICE_LABELS } from "@/features/monitoring/display";
import { FALLBACK_ROUTE, buildDeepLink } from "@/features/monitoring/service-routing";
import { formatAgeShort } from "@/utils/date-formatters";

const { services } = defineProps<{
  // The services this dashboard covers; each open incident gets its own banner.
  services: ServiceType[];
}>();

const TONES = {
  down: {
    box: "border-red-500/30 bg-red-500/10",
    icon: "i-lucide-circle-x",
    text: "text-red-600 dark:text-red-400",
  },
  degraded: {
    box: "border-amber-500/30 bg-amber-500/10",
    icon: "i-lucide-circle-alert",
    text: "text-amber-600 dark:text-amber-400",
  },
};

// The page header beside it already polls these queries.
const { activeIncident } = useServiceStatus({ poll: false });

const toIncident = (incident: OperationalEvent) => ({
  path: FALLBACK_ROUTE,
  query: { ...buildDeepLink(incident), service: String(incident.serviceType) },
});

const banners = computed(() =>
  services
    .map((service) => activeIncident(service))
    .filter((incident): incident is OperationalEvent => incident !== undefined)
    .map((incident) => {
      const down = incident.severity === OperationalEventSeverity.Failure;

      return {
        detail: EVENT_CODE_LABELS[incident.code],
        id: incident.id,
        title: `${SERVICE_LABELS[incident.serviceType]} incident open for ${formatAgeShort(incident.createdAt)}`,
        to: toIncident(incident),
        tone: down ? TONES.down : TONES.degraded,
      };
    }),
);
</script>
