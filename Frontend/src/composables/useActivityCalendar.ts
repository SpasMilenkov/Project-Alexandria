import { type Ref, computed } from "vue";

import type { ActivityStatisticsOverview } from "@/api/activity";

import { OperationType } from "@/enums/operation-type";
import { buildYearGrid } from "@/features/calendar/year-grid";
import { localDayKey } from "@/utils/date-formatters";

export type ActivityBreakdown = Partial<Record<OperationType, number>>;

// C# serializes enum keys as their string names ("Create", "Read" …).
// Normalize them to numeric OperationType values so all lookups work correctly.
// oxlint-disable-next-line sort-keys
const OP_NAME_TO_VALUE: Record<string, OperationType> = {
  Read: OperationType.Read,
  Create: OperationType.Create,
  Update: OperationType.Update,
  Delete: OperationType.Delete,
  Login: OperationType.Login,
  Logout: OperationType.Logout,
};

const normalizeBreakdown = (raw: ActivityBreakdown): ActivityBreakdown => {
  const result: ActivityBreakdown = {};
  for (const [k, v] of Object.entries(raw)) {
    if (!v) continue;
    // Key may already be numeric (future-proof) or a string name from C#
    const op = isNaN(Number(k)) ? OP_NAME_TO_VALUE[k] : (Number(k) as OperationType);
    if (op !== undefined) result[op] = v;
  }
  return result;
};

export const useActivityCalendar = (
  data: Ref<ActivityStatisticsOverview | undefined>,
  selectedYear: Ref<number>,
  selectedOperation: Ref<OperationType | null>,
) =>
  computed(() => {
    const op = selectedOperation.value;

    return buildYearGrid<ActivityBreakdown>(selectedYear.value, (date) => {
      // The API keys days as UTC days; the cell for a date shows the UTC day of the same name.
      const summary = data.value?.activityPerDay[localDayKey(date)];
      if (!summary) return undefined;

      const details = normalizeBreakdown(summary.countPerOperation);

      return { count: op === null ? summary.totalOperations : (details[op] ?? 0), details };
    });
  });
