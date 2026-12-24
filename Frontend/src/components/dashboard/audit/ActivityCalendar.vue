<script setup lang="ts">
import { useQuery } from "@pinia/colada";
import { computed, ref, watch } from "vue";

import type { EntityType } from "@/enums/entity-type";

import CalendarHeatmap from "@/components/common/calendar/CalendarHeatmap.vue";
import { type ActivityBreakdown, useActivityCalendar } from "@/composables/useActivityCalendar";
import { OperationType } from "@/enums/operation-type";
import { utcDayRange } from "@/features/audit/query";
import { CALENDAR_RAMPS, type CalendarRamp } from "@/features/calendar/heatmap";
import { type CalendarDay } from "@/features/calendar/year-grid";
import { activitySummary } from "@/queries/activities";
import { useAuthStore } from "@/stores/auth";

const {
  entityType = undefined,
  from = undefined,
  to = undefined,
} = defineProps<{
  entityType?: EntityType;
  // The page's date filter, so a day picked here clears once that filter changes elsewhere.
  from?: string;
  to?: string;
}>();

const emit = defineEmits<{
  "select-day": [range: { from: string; to: string } | null];
}>();

const authStore = useAuthStore();

const selectedYear = ref(new Date().getFullYear());
const selectedOperation = ref<OperationType | null>(null);
const selectedDay = ref<CalendarDay<ActivityBreakdown> | null>(null);

const LABELS = {
  error: "Failed to load activity",
  filter: "Filter by operation",
  loading: "Loading activity calendar",
  none: "activity",
  unit: "action",
};

const FILTERS: { label: string; value: OperationType | null }[] = [
  { label: "All", value: null },
  { label: "Create", value: OperationType.Create },
  { label: "Read", value: OperationType.Read },
  { label: "Update", value: OperationType.Update },
  { label: "Delete", value: OperationType.Delete },
];

// Always the full year; the mobile month view slices it client-side.
const { data, error, isPlaceholderData } = useQuery(() =>
  activitySummary({
    query: {
      endDate: new Date(Date.UTC(selectedYear.value + 1, 0, 1)),
      entityType,
      startDate: new Date(Date.UTC(selectedYear.value, 0, 1)),
    },
    userId: authStore.user?.user.id ?? "",
  }),
);

const grid = useActivityCalendar(data, selectedYear, selectedOperation);

// While another year loads, the placeholder is still the previous year's data and fills no cell.
const hasData = computed(
  () => data.value !== undefined && !(isPlaceholderData.value && grid.value.total === 0),
);

// A filter change rescales the heatmap, so a picked day may no longer mean the same thing.
watch(
  () => entityType,
  () => {
    selectedDay.value = null;
  },
);

const dayRange = (day: CalendarDay<ActivityBreakdown> | null) => {
  if (!day?.date) return null;

  return utcDayRange(day.date.getFullYear(), day.date.getMonth(), day.date.getDate());
};

const isPageFilter = (range: { from: string; to: string } | null) =>
  Boolean(range) && range?.from === from && range?.to === to;

watch(
  () => [from, to] as const,
  () => {
    const range = dayRange(selectedDay.value);
    if (range && !isPageFilter(range)) selectedDay.value = null;
  },
);

// Clearing a day only clears the page filter while that filter is still the day's own.
watch(selectedDay, (day, previous) => {
  const range = dayRange(day);
  if (range) {
    emit("select-day", range);
    return;
  }

  if (isPageFilter(dayRange(previous ?? null))) emit("select-day", null);
});

const OPERATION_RAMPS: Partial<Record<OperationType, CalendarRamp>> = {
  [OperationType.Create]: CALENDAR_RAMPS.emerald,
  [OperationType.Read]: CALENDAR_RAMPS.sky,
  [OperationType.Update]: CALENDAR_RAMPS.amber,
  [OperationType.Delete]: CALENDAR_RAMPS.rose,
};

const activeRamp = computed(() => {
  if (selectedOperation.value === null) return CALENDAR_RAMPS.emerald;
  return OPERATION_RAMPS[selectedOperation.value] ?? CALENDAR_RAMPS.emerald;
});

const legend = computed(() => [{ after: "More", before: "Less", ramp: activeRamp.value }]);

const OP_LABELS: Partial<Record<OperationType, string>> = {
  [OperationType.Create]: "Create",
  [OperationType.Read]: "Read",
  [OperationType.Update]: "Update",
  [OperationType.Delete]: "Delete",
  [OperationType.Login]: "Login",
  [OperationType.Logout]: "Logout",
};

type BadgeColor = "success" | "error" | "warning" | "info" | "neutral";

const OP_BADGE_COLORS: Partial<Record<OperationType, BadgeColor>> = {
  [OperationType.Create]: "success",
  [OperationType.Read]: "neutral",
  [OperationType.Update]: "warning",
  [OperationType.Delete]: "error",
  [OperationType.Login]: "info",
};

const breakdownEntries = (breakdown: ActivityBreakdown): [OperationType, number][] =>
  Object.entries(breakdown).map(([op, count]) => [Number(op) as OperationType, count]);
</script>

<template>
  <CalendarHeatmap
    v-model:year="selectedYear"
    v-model:filter="selectedOperation"
    v-model:selected-day="selectedDay"
    :grid="grid"
    :has-data="hasData"
    :error="error"
    :ramp-for="() => activeRamp"
    :legend="legend"
    :filters="FILTERS"
    :labels="LABELS"
  >
    <template #day-details="{ details }">
      <UBadge
        v-for="[op, count] in breakdownEntries(details)"
        :key="op"
        :color="OP_BADGE_COLORS[op] ?? 'neutral'"
        variant="subtle"
        size="sm"
      >
        {{ OP_LABELS[op] ?? op }}: {{ count }}
      </UBadge>
    </template>
  </CalendarHeatmap>
</template>
