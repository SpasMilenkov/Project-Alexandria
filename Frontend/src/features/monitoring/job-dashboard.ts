import { JobStatus, StatsBucket } from "@/enums";
import { formatDuration } from "@/utils/date-formatters";

const HOUR_MS = 60 * 60 * 1000;
const DAY_MS = 24 * HOUR_MS;

export type DashboardWindow = "day" | "week";

export interface DashboardWindowSettings {
  ms: number;
  bucket: StatsBucket;
  unit: "hour" | "day";
}

// One choice sets both span and bar size, so the chart never shows a single bar or 168 slivers.
export const DASHBOARD_WINDOWS: Record<DashboardWindow, DashboardWindowSettings> = {
  day: { bucket: StatsBucket.Hour, ms: DAY_MS, unit: "hour" },
  week: { bucket: StatsBucket.Day, ms: 7 * DAY_MS, unit: "day" },
};

export const DASHBOARD_WINDOW_OPTIONS: { label: string; value: DashboardWindow }[] = [
  { label: "24h", value: "day" },
  { label: "7d", value: "week" },
];

export const DASHBOARD_WINDOW_LABELS: Record<DashboardWindow, string> = { day: "24h", week: "7d" };

/** The jobs that ended in one bucket; every worker's trend endpoint returns this shape. */
export interface JobRatePoint {
  bucketStart: string;
  total: number;
  failed: number;
}

export interface JobDurationStats {
  p50Minutes: number;
  p90Minutes: number;
  sampleCount: number;
}

export const formatSeconds = (seconds: number) => formatDuration(seconds, { style: "short" });

// The median says what a normal job takes; the 90th percentile shows how slow the slow ones get.
export const percentileTiming = (
  duration: JobDurationStats | null,
  noun: { one: string; many: string } = { many: "jobs", one: "job" },
): string => {
  if (!duration || duration.sampleCount === 0)
    return `No finished ${noun.many} in the last 30 days.`;

  return `Over the last 30 days a ${noun.one} usually took ${formatSeconds(duration.p50Minutes * 60)}; the slowest tenth took over ${formatSeconds(duration.p90Minutes * 60)}.`;
};

export interface JobStatusCount {
  status: number;
  count: number;
}

const truncateUtc = (ms: number, unit: "hour" | "day"): number => {
  const date = new Date(ms);

  if (unit === "day") return Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate());

  return Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate(), date.getUTCHours());
};

/** Every bucket start in [from, to), matching the server's UTC buckets, so quiet hours show as gaps. */
export const bucketStarts = (from: number, to: number, unit: "hour" | "day"): number[] => {
  const step = unit === "day" ? DAY_MS : HOUR_MS;
  const starts: number[] = [];

  for (let start = truncateUtc(from, unit); start < to; start += step) starts.push(start);

  return starts;
};

export const pointsByBucket = <T extends JobRatePoint>(points: T[]) =>
  new Map(points.map((point) => [Date.parse(point.bucketStart), point]));

export interface FinishedSeries {
  starts: number[];
  succeeded: number[];
  failed: number[];
}

/** One worker's finished jobs per bucket, split so failures can stack on top. */
export const finishedSeries = (points: JobRatePoint[], starts: number[]): FinishedSeries => {
  const byStart = pointsByBucket(points);

  return {
    failed: starts.map((start) => byStart.get(start)?.failed ?? 0),
    starts,
    succeeded: starts.map((start) => {
      const point = byStart.get(start);

      return point ? point.total - point.failed : 0;
    }),
  };
};

export interface WindowTotals {
  finished: number;
  failed: number;
}

export const windowTotals = (points: JobRatePoint[]): WindowTotals => {
  const total = points.reduce((sum, point) => sum + point.total, 0);
  const failed = points.reduce((sum, point) => sum + point.failed, 0);

  return { failed, finished: total - failed };
};

export interface QueueCounts {
  waiting: number;
  running: number;
}

const countOf = (counts: JobStatusCount[], status: JobStatus): number =>
  counts.find((entry) => entry.status === status)?.count ?? 0;

// A job asked to stop is still holding the worker until it does, so it counts as running.
export const queueCounts = (counts: JobStatusCount[]): QueueCounts => ({
  running: countOf(counts, JobStatus.Processing) + countOf(counts, JobStatus.CancellationRequested),
  waiting: countOf(counts, JobStatus.Queued),
});
