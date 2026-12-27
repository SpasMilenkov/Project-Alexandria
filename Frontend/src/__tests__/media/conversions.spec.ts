import { CalendarDate } from "@internationalized/date";
import { describe, expect, it } from "vitest";

import type { TranspilationJobResponse } from "@/api/streaming";

import { JobStatus } from "@/enums/job-status";
import {
  addedBetween,
  conversionSeconds,
  failureReason,
  urgentFirst,
} from "@/features/media/conversions";

const job = (
  id: string,
  status: JobStatus,
  createdAt: string,
  extra: Partial<TranspilationJobResponse> = {},
): TranspilationJobResponse => ({
  id,
  versionId: `version-${id}`,
  status,
  isVideo: false,
  progressPercent: 0,
  retryCount: 0,
  audioRungs: [],
  videoRungs: [],
  representations: [],
  createdAt,
  ...extra,
});

describe("conversions", () => {
  it("lists failed, running and waiting jobs before the rest, newest first", () => {
    const urgent = [
      job("old-failure", JobStatus.Failed, "2026-01-01T00:00:00Z"),
      job("running", JobStatus.Processing, "2026-02-01T00:00:00Z"),
    ];
    const page = [
      job("ready-new", JobStatus.Ready, "2026-03-05T00:00:00Z"),
      job("waiting", JobStatus.Queued, "2026-03-04T00:00:00Z"),
      job("cancelled", JobStatus.Cancelled, "2026-03-03T00:00:00Z"),
      job("ready-old", JobStatus.Ready, "2026-03-02T00:00:00Z"),
    ];

    expect(urgentFirst(urgent, page).map(({ id }) => id)).toEqual([
      "old-failure",
      "running",
      "waiting",
      "ready-new",
      "cancelled",
      "ready-old",
    ]);
  });

  it("shows a job once, with the page's newer copy", () => {
    const createdAt = "2026-03-01T00:00:00Z";
    const rows = urgentFirst(
      [job("a", JobStatus.Processing, createdAt)],
      [job("a", JobStatus.Ready, createdAt)],
    );

    expect(rows.map(({ status }) => status)).toEqual([JobStatus.Ready]);
  });

  it.each([
    ["stalled: no progress within the recovery threshold", "stopped partway"],
    ["'ffmpeg' exceeded its 02:00:00 time limit and was killed.", "took too long"],
    ["'/tmp/a.mkv' has no video stream to transcode.", "no video in the file"],
    ["ffprobe failed on '/tmp/a.mkv' (exit 1): moov atom not found", "couldn't read the file"],
    ["ffmpeg failed during 'hls' on '/tmp/a.mkv' (exit 1): bad", "couldn't convert the file"],
    ["something new", undefined],
    [undefined, undefined],
  ])("explains %s", (detail, reason) => {
    expect(failureReason(detail)).toBe(reason);
  });

  it("filters by whole local days, the last one included", () => {
    const day = (date: number) => new CalendarDate(2026, 3, date);

    expect(addedBetween({ start: day(4), end: day(6) })).toEqual({
      createdAfter: new Date(2026, 2, 4).toISOString(),
      createdBefore: new Date(2026, 2, 6, 23, 59, 59, 999).toISOString(),
    });
    expect(addedBetween({})).toEqual({});
  });

  it("measures finished runs only", () => {
    const times = { startedAt: "2026-03-01T00:00:00Z", completedAt: "2026-03-01T00:01:30Z" };

    expect(conversionSeconds(job("a", JobStatus.Ready, times.startedAt, times))).toBe(90);
    expect(conversionSeconds(job("b", JobStatus.Processing, times.startedAt, times))).toBe(
      undefined,
    );
    expect(conversionSeconds(job("c", JobStatus.Ready, times.startedAt))).toBe(undefined);
  });
});
