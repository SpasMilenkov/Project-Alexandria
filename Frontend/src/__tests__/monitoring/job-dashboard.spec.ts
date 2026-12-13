import { describe, expect, it } from "vitest";

import { JobStatus } from "@/enums";
import {
  bucketStarts,
  finishedSeries,
  queueCounts,
  windowTotals,
} from "@/features/monitoring/job-dashboard";

const at = (iso: string) => Date.parse(iso);

describe("bucketStarts", () => {
  it("starts at the UTC hour holding the window's start and stops before its end", () => {
    const starts = bucketStarts(at("2026-12-12T09:40:00Z"), at("2026-12-12T12:10:00Z"), "hour");

    expect(starts.map((start) => new Date(start).toISOString())).toEqual([
      "2026-12-12T09:00:00.000Z",
      "2026-12-12T10:00:00.000Z",
      "2026-12-12T11:00:00.000Z",
      "2026-12-12T12:00:00.000Z",
    ]);
  });

  it("steps by UTC day for the week view", () => {
    expect(
      bucketStarts(at("2026-12-05T13:00:00Z"), at("2026-12-12T13:00:00Z"), "day"),
    ).toHaveLength(8);
  });
});

describe("finishedSeries", () => {
  it("fills quiet buckets with zeros and keeps failures apart", () => {
    const starts = bucketStarts(at("2026-12-12T09:00:00Z"), at("2026-12-12T12:00:00Z"), "hour");

    expect(
      finishedSeries([{ bucketStart: "2026-12-12T10:00:00Z", failed: 1, total: 4 }], starts),
    ).toEqual({ failed: [0, 1, 0], starts, succeeded: [0, 3, 0] });
  });
});

describe("windowTotals", () => {
  it("splits finished jobs from failed ones", () => {
    expect(
      windowTotals([
        { bucketStart: "2026-12-12T09:00:00Z", failed: 1, total: 4 },
        { bucketStart: "2026-12-12T10:00:00Z", failed: 0, total: 6 },
      ]),
    ).toEqual({ failed: 1, finished: 9 });
  });
});

describe("queueCounts", () => {
  it("counts a job asked to stop as still running", () => {
    expect(
      queueCounts([
        { count: 5, status: JobStatus.Queued },
        { count: 2, status: JobStatus.Processing },
        { count: 1, status: JobStatus.CancellationRequested },
        { count: 40, status: JobStatus.Ready },
      ]),
    ).toEqual({ running: 3, waiting: 5 });
  });
});
