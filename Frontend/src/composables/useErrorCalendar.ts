import { type Ref, computed } from "vue";

import type { ErrorAggregate } from "@/api/monitoring";

import { OperationalEventSeverity, type ServiceType } from "@/enums";
import { buildYearGrid } from "@/features/calendar/year-grid";
import { localDayKey } from "@/utils/date-formatters";

export interface CalendarBreakdownEntry {
  service: ServiceType;
  severity: OperationalEventSeverity;
  count: number;
}

export interface ErrorDayDetails {
  entries: CalendarBreakdownEntry[];
  // True when any Failure is among the day's counted events, which drives the red or amber hue.
  hasFailure: boolean;
}

export const useErrorCalendar = (
  data: Ref<ErrorAggregate[] | undefined>,
  selectedYear: Ref<number>,
  selectedService: Ref<ServiceType | null>,
) => {
  const byDay = computed(() => {
    const map = new Map<string, CalendarBreakdownEntry[]>();
    for (const aggregate of data.value ?? []) {
      if (!aggregate.count) continue;
      const list = map.get(aggregate.day) ?? [];
      list.push({
        service: aggregate.serviceType,
        severity: aggregate.severity,
        count: aggregate.count,
      });
      map.set(aggregate.day, list);
    }
    return map;
  });

  return computed(() => {
    const service = selectedService.value;

    return buildYearGrid<ErrorDayDetails>(selectedYear.value, (date) => {
      const entries = (byDay.value.get(localDayKey(date)) ?? [])
        .filter((entry) => service === null || entry.service === service)
        .sort((a, b) => b.count - a.count);

      return {
        count: entries.reduce((sum, entry) => sum + entry.count, 0),
        details: {
          entries,
          hasFailure: entries.some((entry) => entry.severity === OperationalEventSeverity.Failure),
        },
      };
    });
  });
};
