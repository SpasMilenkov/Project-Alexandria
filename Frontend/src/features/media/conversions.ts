import { getLocalTimeZone } from "@internationalized/date";

import type { TranspilationJobQuery, TranspilationJobResponse } from "@/api/streaming";
import type { DateRangeValue } from "@/components/common/DateRangeFilter.vue";

import { JobStatus } from "@/enums/job-status";

/** Shared by the header and every row, which are separate grids that have to line up. */
export const CONVERSION_COLUMNS =
  "@5xl:grid-cols-[minmax(0,3fr)_minmax(0,1.6fr)_minmax(0,2.6fr)_4.5rem_5.5rem_7rem]";

const URGENCY: Partial<Record<JobStatus, number>> = {
  [JobStatus.Failed]: 0,
  [JobStatus.Processing]: 1,
  [JobStatus.CancellationRequested]: 1,
  [JobStatus.Queued]: 2,
};

const SETTLED = 3;

const urgency = (job: TranspilationJobResponse) => URGENCY[job.status] ?? SETTLED;

/**
 * Failed jobs first, then running, then waiting, then everything else, newest first in each.
 * `urgent` brings in jobs too old for the page, and the page's copy wins because it refreshes
 * more often.
 */
export const urgentFirst = (
  urgent: TranspilationJobResponse[],
  page: TranspilationJobResponse[],
): TranspilationJobResponse[] => {
  const byId = new Map([...urgent, ...page].map((job) => [job.id, job]));

  return [...byId.values()].sort(
    (a, b) => urgency(a) - urgency(b) || Date.parse(b.createdAt) - Date.parse(a.createdAt),
  );
};

/** Whole days in the viewer's time zone, the one the list shows its times in. */
export const addedBetween = ({
  start,
  end,
}: DateRangeValue): Pick<TranspilationJobQuery, "createdAfter" | "createdBefore"> => {
  if (!start || !end) return {};

  const zone = getLocalTimeZone();
  const nextDay = end.add({ days: 1 }).toDate(zone);

  return {
    createdAfter: start.toDate(zone).toISOString(),
    // The server includes the end time itself, so stop just short of the next day.
    createdBefore: new Date(nextDay.getTime() - 1).toISOString(),
  };
};

// Matched against the worker's own messages; an unknown one only shows in the error details.
const FAILURE_REASONS: readonly (readonly [RegExp, string])[] = [
  [/^stalled:/u, "stopped partway"],
  [/exceeded its .+ time limit/u, "took too long"],
  [/has no video stream/u, "no video in the file"],
  [/^ffprobe /u, "couldn't read the file"],
  [/^ffmpeg /u, "couldn't convert the file"],
];

export const failureReason = (errorDetail?: string): string | undefined => {
  if (!errorDetail) return undefined;

  return FAILURE_REASONS.find(([pattern]) => pattern.test(errorDetail))?.[1];
};

/** How long the last run took. Only finished runs have both times from the same run. */
export const conversionSeconds = (job: TranspilationJobResponse): number | undefined => {
  if (job.status !== JobStatus.Ready && job.status !== JobStatus.Failed) return undefined;
  if (!job.startedAt || !job.completedAt) return undefined;

  const seconds = (Date.parse(job.completedAt) - Date.parse(job.startedAt)) / 1000;

  return seconds >= 0 ? seconds : undefined;
};
