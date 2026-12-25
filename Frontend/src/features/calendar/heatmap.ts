/** Cell colours by intensity, from an empty day to the busiest one. */
export type CalendarRamp = readonly [string, string, string, string, string];

const EMPTY_CELL = "bg-gray-400/20 dark:bg-gray-500/20";

const EMERALD: CalendarRamp = [
  EMPTY_CELL,
  "bg-emerald-200 dark:bg-emerald-900",
  "bg-emerald-400 dark:bg-emerald-700",
  "bg-emerald-600 dark:bg-emerald-500",
  "bg-emerald-800 dark:bg-emerald-300",
];

const SKY: CalendarRamp = [
  EMPTY_CELL,
  "bg-sky-200 dark:bg-sky-900",
  "bg-sky-400 dark:bg-sky-700",
  "bg-sky-600 dark:bg-sky-500",
  "bg-sky-800 dark:bg-sky-300",
];

const AMBER: CalendarRamp = [
  EMPTY_CELL,
  "bg-amber-200 dark:bg-amber-900",
  "bg-amber-400 dark:bg-amber-700",
  "bg-amber-600 dark:bg-amber-500",
  "bg-amber-800 dark:bg-amber-300",
];

const ROSE: CalendarRamp = [
  EMPTY_CELL,
  "bg-rose-200 dark:bg-rose-900",
  "bg-rose-400 dark:bg-rose-700",
  "bg-rose-600 dark:bg-rose-500",
  "bg-rose-800 dark:bg-rose-300",
];

const RED: CalendarRamp = [
  EMPTY_CELL,
  "bg-red-200 dark:bg-red-900",
  "bg-red-400 dark:bg-red-700",
  "bg-red-600 dark:bg-red-500",
  "bg-red-800 dark:bg-red-300",
];

export const CALENDAR_RAMPS = { amber: AMBER, emerald: EMERALD, red: RED, rose: ROSE, sky: SKY };

export interface CalendarLegendRow {
  before: string;
  after?: string;
  ramp: CalendarRamp;
}

export interface CalendarLabels {
  /** Singular noun for what a day counts, such as "incident". */
  unit: string;
  /** Follows "No", such as "incidents" in "No incidents recorded for 2026". */
  none: string;
  error: string;
  filter: string;
  loading: string;
}
