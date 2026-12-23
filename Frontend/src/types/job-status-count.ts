import type { JobStatus } from "@/enums";

/** How many of a worker's jobs are in one state; every job dashboard endpoint returns these. */
export interface JobStatusCount {
  status: JobStatus;
  count: number;
}
