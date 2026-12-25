<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref } from "vue";

import type { ServiceType } from "@/enums";

import CalendarHeatmap from "@/components/common/calendar/CalendarHeatmap.vue";
import { type ErrorDayDetails, useErrorCalendar } from "@/composables/useErrorCalendar";
import { useLiveRefresh } from "@/composables/useLiveRefresh";
import { CALENDAR_RAMPS } from "@/features/calendar/heatmap";
import { type CalendarDay } from "@/features/calendar/year-grid";
import {
  MONITORED_SERVICES,
  SERVICE_LABELS,
  SEVERITY_BADGE_COLORS,
  SEVERITY_LABELS,
} from "@/features/monitoring/display";
import { errorCalendar } from "@/queries/monitoring";

const emit = defineEmits<{ viewDay: [date: Date] }>();

const selectedYear = ref(new Date().getFullYear());
const selectedService = ref<ServiceType | null>(null);
const selectedDay = ref<CalendarDay<ErrorDayDetails> | null>(null);

const LABELS = {
  error: "Failed to load incident calendar",
  filter: "Filter by service",
  loading: "Loading incident calendar",
  none: "incidents",
  unit: "incident",
};

const FILTERS: { label: string; value: ServiceType | null }[] = [
  { label: "All", value: null },
  ...MONITORED_SERVICES.map((service) => ({ label: SERVICE_LABELS[service], value: service })),
];

const LEGEND = [
  { before: "Failure", ramp: CALENDAR_RAMPS.red },
  { before: "Degraded", ramp: CALENDAR_RAMPS.amber },
];

// Always the full year; the mobile month view slices it client-side.
const range = computed(() => ({
  from: new Date(Date.UTC(selectedYear.value, 0, 1)),
  to: new Date(Date.UTC(selectedYear.value + 1, 0, 1)),
}));

const { data, error, refetch } = useQuery(() => errorCalendar(range.value));

useLiveRefresh(refetch, 60_000);

const grid = useErrorCalendar(data, selectedYear, selectedService);

// Any Failure turns the day red, only Partial/Degraded is amber; intensity stays count-scaled.
const rampFor = (day: CalendarDay<ErrorDayDetails>) =>
  day.details?.hasFailure ? CALENDAR_RAMPS.red : CALENDAR_RAMPS.amber;

const viewSelectedDay = () => {
  const date = selectedDay.value?.date;
  if (!date) return;

  emit("viewDay", date);
  selectedDay.value = null;
};
</script>

<template>
  <CalendarHeatmap
    v-model:year="selectedYear"
    v-model:filter="selectedService"
    v-model:selected-day="selectedDay"
    :grid="grid"
    :has-data="data !== undefined"
    :error="error"
    :ramp-for="rampFor"
    :legend="LEGEND"
    :filters="FILTERS"
    :labels="LABELS"
  >
    <template #day-details="{ details }">
      <UBadge
        v-for="entry in details.entries"
        :key="`${entry.service}-${entry.severity}`"
        :color="SEVERITY_BADGE_COLORS[entry.severity]"
        variant="subtle"
        size="sm"
      >
        {{ SERVICE_LABELS[entry.service] ?? entry.service }} ·
        {{ SEVERITY_LABELS[entry.severity] }}: {{ entry.count }}
      </UBadge>
    </template>

    <template #day-actions>
      <UButton
        size="xs"
        color="primary"
        variant="outline"
        icon="i-lucide-list"
        @click="viewSelectedDay"
      >
        View events
      </UButton>
    </template>
  </CalendarHeatmap>
</template>
