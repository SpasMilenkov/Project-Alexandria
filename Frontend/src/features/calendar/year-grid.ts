import { chunkArray } from "@/utils/chunk";

export interface CalendarDay<TDetails> {
  date: Date | null;
  dayOfYear: number;
  count: number;
  // What the day's count is made of; null on padding and on days without data.
  details: TDetails | null;
  isPadding: boolean;
  intensity: 0 | 1 | 2 | 3 | 4;
}

export interface CalendarMonthBlock<TDetails> {
  label: string;
  month: number;
  weeks: CalendarDay<TDetails>[][];
}

export interface YearGrid<TDetails> {
  weeks: CalendarDay<TDetails>[][];
  monthBlocks: CalendarMonthBlock<TDetails>[];
  total: number;
}

const MONTH_NAMES = [
  "Jan",
  "Feb",
  "Mar",
  "Apr",
  "May",
  "Jun",
  "Jul",
  "Aug",
  "Sep",
  "Oct",
  "Nov",
  "Dec",
];

const computeIntensity = (count: number, max: number): 0 | 1 | 2 | 3 | 4 => {
  if (count === 0 || max === 0) return 0;
  const ratio = count / max;
  if (ratio <= 0.25) return 1;
  if (ratio <= 0.5) return 2;
  if (ratio <= 0.75) return 3;
  return 4;
};

const paddingDay = <TDetails>(): CalendarDay<TDetails> => ({
  count: 0,
  date: null,
  dayOfYear: -1,
  details: null,
  intensity: 0,
  isPadding: true,
});

export const isInMonth = <TDetails>(day: CalendarDay<TDetails>, month: number): boolean =>
  day.date?.getMonth() === month;

/** A year of days in Monday-first weeks, with each day's intensity scaled to the busiest one. */
export const buildYearGrid = <TDetails>(
  year: number,
  dayAt: (date: Date) => { count: number; details: TDetails } | undefined,
): YearGrid<TDetails> => {
  const days: { count: number; date: Date; details: TDetails | null }[] = [];

  for (
    let date = new Date(year, 0, 1);
    date.getFullYear() === year;
    date = new Date(year, 0, days.length + 1)
  ) {
    const found = dayAt(date);
    days.push({ count: found?.count ?? 0, date, details: found?.details ?? null });
  }

  const maxCount = Math.max(...days.map((day) => day.count));
  const startOffset = (new Date(year, 0, 1).getDay() + 6) % 7;

  const slots: CalendarDay<TDetails>[] = [
    ...Array.from({ length: startOffset }, () => paddingDay<TDetails>()),
    ...days.map((day, index) => ({
      ...day,
      dayOfYear: index + 1,
      intensity: computeIntensity(day.count, maxCount),
      isPadding: false,
    })),
  ];

  while (slots.length % 7 !== 0) slots.push(paddingDay());

  const weeks = chunkArray(slots, 7);

  return {
    // Weeks straddling two months appear in both blocks, with the other month's days blanked out.
    monthBlocks: MONTH_NAMES.map((label, month) => ({
      label,
      month,
      weeks: weeks
        .filter((week) => week.some((day) => isInMonth(day, month)))
        .map((week) => week.map((day) => (isInMonth(day, month) ? day : paddingDay<TDetails>()))),
    })),
    total: days.reduce((sum, day) => sum + day.count, 0),
    weeks,
  };
};
