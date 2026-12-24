<script setup lang="ts" generic="TDetails, TFilter extends string | number">
import { useMediaQuery } from "@vueuse/core";
import { computed, useTemplateRef, watch } from "vue";

import type { CalendarLabels, CalendarLegendRow, CalendarRamp } from "@/features/calendar/heatmap";

import { isAuthError } from "@/api/errors";
import BlockSpinner from "@/components/common/BlockSpinner.vue";
import CalendarHeatmapTooltip from "@/components/common/calendar/CalendarHeatmapTooltip.vue";
import { useCalendarNav } from "@/composables/useCalendarNav";
import { type CalendarDay, type YearGrid, isInMonth } from "@/features/calendar/year-grid";
import { formatCount } from "@/utils/count";
import { formatDayMonth, formatFullDate, formatMonthYear } from "@/utils/date-formatters";

const { grid, hasData, error, rampFor, legend, filters, labels } = defineProps<{
  grid: YearGrid<TDetails>;
  // False until the shown year has loaded, so a pending year never reads as an empty one.
  hasData: boolean;
  error: Error | null;
  rampFor: (day: CalendarDay<TDetails>) => CalendarRamp;
  legend: readonly CalendarLegendRow[];
  filters: readonly { label: string; value: TFilter | null }[];
  labels: CalendarLabels;
}>();

defineSlots<{
  "day-details": (props: { details: TDetails }) => unknown;
  "day-actions": () => unknown;
}>();

const year = defineModel<number>("year", { required: true });
const filter = defineModel<TFilter | null>("filter", { required: true });
const selectedDay = defineModel<CalendarDay<TDetails> | null>("selectedDay", { required: true });

const isMobile = useMediaQuery("(max-width: 767px)");

const {
  canGoBack,
  canGoBackMonth,
  canGoForward,
  canGoForwardMonth,
  month,
  nextMonth,
  nextYear,
  prevMonth,
  prevYear,
} = useCalendarNav(year);

// The picked day leaves the screen or changes its meaning with any of these.
watch([year, month, filter], () => {
  selectedDay.value = null;
});

const mobileMonthLabel = computed(() => formatMonthYear(new Date(year.value, month.value)));

const visibleError = computed(() => {
  if (!error || isAuthError(error)) return null;
  return error;
});

// Column 1 holds the weekday labels; each month block is followed by a spacer track.
const desktopMonths = computed(() => {
  let nextColumn = 2;

  return grid.monthBlocks.map((block) => {
    const startColumn = nextColumn;
    nextColumn += block.weeks.length + 1;

    return { ...block, startColumn };
  });
});

const MONTH_SPACER = "0.25rem";

// Week columns fill the card up to a comfortable cell size; narrow widths scroll horizontally.
const heatmapStyle = computed(() => {
  const monthTracks = desktopMonths.value.map(
    (block) => `repeat(${block.weeks.length}, minmax(0, 1.5rem))`,
  );

  return { gridTemplateColumns: `max-content ${monthTracks.join(` ${MONTH_SPACER} `)}` };
});

// Weeks straddling a month boundary are kept so the grid stays aligned; foreign days render dimmed.
const mobileDays = computed(() =>
  grid.weeks.filter((week) => week.some((day) => isInMonth(day, month.value))).flat(),
);

const isForeignMonthCell = (day: CalendarDay<TDetails>): boolean =>
  !day.isPadding && !isInMonth(day, month.value);

const displayTotal = computed(() => {
  if (!isMobile.value) return grid.total;

  return mobileDays.value
    .filter((day) => isInMonth(day, month.value))
    .reduce((sum, day) => sum + day.count, 0);
});

const isEmpty = computed(() => displayTotal.value === 0);

const isSelectable = (day: CalendarDay<TDetails>): boolean => !day.isPadding && day.count > 0;

const isSelected = (day: CalendarDay<TDetails>): boolean =>
  !day.isPadding && selectedDay.value?.dayOfYear === day.dayOfYear;

const selectDay = (day: CalendarDay<TDetails>) => {
  if (!isSelectable(day)) return;
  selectedDay.value = isSelected(day) ? null : day;
};

const tooltip = useTemplateRef("tooltip");

const tooltipText = (day: CalendarDay<TDetails>, date: Date): string => {
  const dateStr = formatDayMonth(date);
  if (day.count === 0) return `No ${labels.none} · ${dateStr}`;

  return `${formatCount(day.count, labels.unit)} · ${dateStr}`;
};

const onCellEnter = (event: MouseEvent, day: CalendarDay<TDetails>) => {
  if (day.date) tooltip.value?.show(event, tooltipText(day, day.date));
};

const cellClass = (day: CalendarDay<TDetails>): string[] => {
  if (day.isPadding) return ["invisible"];

  const classes = [rampFor(day)[day.intensity]];
  if (isSelectable(day)) classes.push("interactive");
  if (isSelected(day)) classes.push("selected");

  return classes;
};

// Foreign-month days stay visible for orientation but never read as intensity.
const mobileCellClass = (day: CalendarDay<TDetails>): string[] => {
  if (isForeignMonthCell(day)) return ["bg-gray-400/10 dark:bg-gray-500/10"];

  return cellClass(day);
};

// Intensity 3 and 4 are dark in light mode and light in dark mode, so the number flips.
const mobileDayNumberClass = (day: CalendarDay<TDetails>): string => {
  if (isForeignMonthCell(day)) return "text-gray-400 dark:text-gray-600";
  if (day.count === 0) return "text-gray-500 dark:text-gray-500";
  if (day.intensity >= 3) return "text-white dark:text-gray-900";
  return "text-gray-800 dark:text-gray-100";
};

const MOBILE_DAY_HEADERS = ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"];

const DAY_LABELS = ["Mon", "", "Wed", "", "Fri", "", ""];

const dayTitle = (day: CalendarDay<TDetails>): string =>
  day.date ? formatFullDate(day.date, { compact: isMobile.value }) : "";
</script>

<template>
  <section
    class="flex flex-col gap-4 rounded-[14px] border border-gray-200/70 p-4 frosted-glass glass-surface md:p-5 dark:border-gray-700/70"
  >
    <div class="flex flex-wrap items-center justify-between gap-3">
      <div v-if="isMobile" class="flex w-full items-center justify-between gap-2">
        <UButton
          icon="i-lucide-chevron-left"
          color="neutral"
          variant="ghost"
          size="sm"
          class="justify-center"
          :disabled="!canGoBackMonth"
          aria-label="Previous month"
          @click="prevMonth"
        />

        <div class="flex flex-col items-center">
          <span class="text-sm font-semibold text-gray-900 select-none dark:text-gray-100">{{
            mobileMonthLabel
          }}</span>
          <span class="text-xs text-gray-600 tabular-nums dark:text-gray-400">
            {{ formatCount(displayTotal, labels.unit) }}
          </span>
        </div>

        <UButton
          icon="i-lucide-chevron-right"
          color="neutral"
          variant="ghost"
          size="sm"
          class="justify-center"
          :disabled="!canGoForwardMonth"
          aria-label="Next month"
          @click="nextMonth"
        />
      </div>

      <div v-else class="flex items-center gap-2">
        <UButton
          icon="i-lucide-chevron-left"
          color="neutral"
          variant="ghost"
          size="xs"
          class="justify-center"
          :disabled="!canGoBack"
          aria-label="Previous year"
          @click="prevYear"
        />
        <span
          class="w-10 text-center text-sm font-semibold text-gray-900 tabular-nums select-none dark:text-gray-100"
        >
          {{ year }}
        </span>
        <UButton
          icon="i-lucide-chevron-right"
          color="neutral"
          variant="ghost"
          size="xs"
          class="justify-center"
          :disabled="!canGoForward"
          aria-label="Next year"
          @click="nextYear"
        />
        <UBadge color="neutral" variant="subtle" size="sm">
          {{ formatCount(displayTotal, labels.unit) }}
        </UBadge>
      </div>

      <div
        class="flex w-full items-center gap-1 overflow-x-auto md:w-auto md:flex-wrap"
        role="group"
        :aria-label="labels.filter"
      >
        <UButton
          v-for="option in filters"
          :key="String(option.value)"
          :variant="filter === option.value ? 'solid' : 'outline'"
          :color="filter === option.value ? 'primary' : 'neutral'"
          size="xs"
          class="shrink-0"
          @click="filter = option.value"
        >
          {{ option.label }}
        </UButton>
      </div>
    </div>

    <UAlert
      v-if="visibleError"
      color="error"
      variant="subtle"
      icon="i-lucide-alert-circle"
      :title="labels.error"
      :description="visibleError.message"
    />

    <div v-else-if="!hasData" class="flex h-48 items-center justify-center">
      <BlockSpinner :size="24" :aria-label="labels.loading" class="text-gray-500" />
    </div>

    <div
      v-else-if="isEmpty"
      class="flex flex-col items-center justify-center gap-3 py-10 text-center"
    >
      <UIcon name="i-lucide-calendar-x" class="h-12 w-12 text-gray-400 dark:text-gray-600" />
      <p class="text-sm text-gray-600 dark:text-gray-400">
        No {{ labels.none }} recorded for {{ isMobile ? mobileMonthLabel : year }}
      </p>
    </div>

    <div v-else-if="isMobile" class="flex flex-col gap-1.5">
      <div class="grid grid-cols-7 gap-1.5">
        <div
          v-for="label in MOBILE_DAY_HEADERS"
          :key="label"
          class="py-0.5 text-center text-[11px] font-semibold tracking-wide text-gray-600 select-none dark:text-gray-400"
        >
          {{ label }}
        </div>
      </div>

      <div class="grid grid-cols-7 gap-1.5">
        <button
          v-for="(day, idx) in mobileDays"
          :key="idx"
          type="button"
          class="calendar-cell-mobile relative flex aspect-square items-start justify-start rounded-[6px] p-1.5"
          :class="mobileCellClass(day)"
          :disabled="!isSelectable(day) || isForeignMonthCell(day)"
          :aria-label="
            day.date ? `${dayTitle(day)}: ${formatCount(day.count, labels.unit)}` : undefined
          "
          :aria-pressed="isSelected(day)"
          @click="selectDay(day)"
        >
          <span
            v-if="!day.isPadding"
            class="text-[11px] leading-none font-medium select-none"
            :class="mobileDayNumberClass(day)"
          >
            {{ day.date?.getDate() }}
          </span>
        </button>
      </div>
    </div>

    <div v-else class="overflow-x-auto pb-1">
      <div class="grid min-w-[52rem] justify-center gap-1" :style="heatmapStyle">
        <span
          v-for="block in desktopMonths"
          :key="block.label"
          class="pb-0.5 text-[11px] leading-none whitespace-nowrap text-gray-600 dark:text-gray-400"
          :style="{ gridColumn: `${block.startColumn} / span ${block.weeks.length}`, gridRow: 1 }"
        >
          {{ block.label }}
        </span>

        <span
          v-for="(label, di) in DAY_LABELS"
          :key="`day-${di}`"
          class="flex items-center justify-end pr-1.5 text-[11px] leading-none text-gray-600 dark:text-gray-400"
          :style="{ gridColumn: 1, gridRow: di + 2 }"
        >
          {{ label }}
        </span>

        <template v-for="block in desktopMonths" :key="`cells-${block.month}`">
          <template v-for="(week, wi) in block.weeks" :key="wi">
            <div
              v-for="(day, di) in week"
              :key="di"
              class="calendar-cell aspect-square rounded-[3px]"
              :class="cellClass(day)"
              :style="{ gridColumn: block.startColumn + wi, gridRow: di + 2 }"
              @mouseenter="onCellEnter($event, day)"
              @mousemove="tooltip?.move($event)"
              @mouseleave="tooltip?.hide()"
              @click="selectDay(day)"
            />
          </template>
        </template>
      </div>
    </div>

    <div
      v-if="hasData && !visibleError && !isEmpty"
      class="flex flex-wrap items-center justify-end gap-x-5 gap-y-2"
    >
      <div v-for="row in legend" :key="row.before" class="flex items-center gap-1.5">
        <span class="mr-0.5 text-[11px] text-gray-600 dark:text-gray-400">{{ row.before }}</span>
        <div
          v-for="intensity in [0, 1, 2, 3, 4] as const"
          :key="intensity"
          class="h-3.5 w-3.5 rounded-[3px]"
          :class="row.ramp[intensity]"
        />
        <span v-if="row.after" class="ml-0.5 text-[11px] text-gray-600 dark:text-gray-400">{{
          row.after
        }}</span>
      </div>
    </div>

    <Transition
      enter-active-class="transition-all duration-200 ease-out"
      enter-from-class="opacity-0 -translate-y-1"
      enter-to-class="opacity-100 translate-y-0"
      leave-active-class="transition-all duration-150 ease-in"
      leave-from-class="opacity-100 translate-y-0"
      leave-to-class="opacity-0 -translate-y-1"
    >
      <div
        v-if="selectedDay"
        class="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-lg border border-gray-200/70 bg-gray-500/5 px-4 py-3 dark:border-gray-700/70 dark:bg-gray-400/5"
      >
        <div class="flex min-w-0 flex-1 items-center gap-2 sm:flex-none">
          <UIcon
            name="i-lucide-calendar-days"
            class="h-4 w-4 shrink-0 text-gray-600 dark:text-gray-400"
          />
          <span class="truncate text-sm font-medium text-gray-900 dark:text-gray-100">
            {{ dayTitle(selectedDay) }}
          </span>
          <UBadge color="neutral" variant="subtle" size="sm" class="shrink-0">
            {{ selectedDay.count }} total
          </UBadge>
        </div>

        <div class="order-last flex w-full flex-wrap items-center gap-2 sm:order-none sm:w-auto">
          <slot v-if="selectedDay.details" name="day-details" :details="selectedDay.details" />
        </div>

        <div class="ml-auto flex shrink-0 items-center gap-1">
          <slot name="day-actions" />

          <UButton
            icon="i-lucide-x"
            color="neutral"
            variant="ghost"
            size="xs"
            class="justify-center"
            aria-label="Close day details"
            @click="selectedDay = null"
          />
        </div>
      </div>
    </Transition>
  </section>

  <CalendarHeatmapTooltip ref="tooltip" />
</template>

<style scoped>
.calendar-cell {
  transition:
    transform 120ms ease,
    box-shadow 120ms ease,
    background-color 80ms ease;
}

.calendar-cell.interactive {
  cursor: pointer;
}

.calendar-cell.interactive:hover {
  transform: scale(1.2);
  box-shadow: 0 2px 6px rgba(0, 0, 0, 0.25);
  position: relative;
  z-index: 1;
}

.calendar-cell.selected {
  box-shadow:
    0 0 0 2px var(--ui-bg),
    0 0 0 3.5px rgba(107, 114, 128, 0.9);
  position: relative;
  z-index: 2;
}

.calendar-cell-mobile {
  transition:
    background-color 80ms ease,
    box-shadow 120ms ease;
}

.calendar-cell-mobile.interactive:active {
  filter: brightness(0.85);
}

.calendar-cell-mobile.selected {
  box-shadow:
    0 0 0 2px var(--ui-bg),
    0 0 0 3.5px rgba(107, 114, 128, 0.9);
  position: relative;
  z-index: 2;
}

:is(.dark) .calendar-cell.selected,
:is(.dark) .calendar-cell-mobile.selected {
  box-shadow:
    0 0 0 2px var(--ui-bg),
    0 0 0 3.5px rgba(209, 213, 219, 0.8);
}
</style>
