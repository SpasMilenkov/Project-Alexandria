import { describe, expect, it } from "vitest";

import { bucketStarts } from "@/features/monitoring/job-dashboard";
import { storedSummary, throughputSeries } from "@/features/monitoring/preview-dashboard";

const at = (iso: string) => Date.parse(iso);

describe("throughputSeries", () => {
  it("fills quiet buckets with zeros and stacks both workers' failures", () => {
    const starts = bucketStarts(at("2026-12-12T09:00:00Z"), at("2026-12-12T12:00:00Z"), "hour");

    const series = throughputSeries(
      [{ bucketStart: "2026-12-12T09:00:00Z", failed: 1, failureRate: 25, total: 4 }],
      [{ bucketStart: "2026-12-12T11:00:00Z", failed: 2, failureRate: 40, total: 5 }],
      starts,
    );

    expect(series.media).toEqual([3, 0, 0]);
    expect(series.documents).toEqual([0, 0, 3]);
    expect(series.failed).toEqual([1, 0, 2]);
  });
});

describe("storedSummary", () => {
  it("names both kinds and the total size", () => {
    expect(
      storedSummary([
        { count: 1200, kind: 0, totalSizeBytes: 3_000_000 },
        { count: 300, kind: 1, totalSizeBytes: 12_000_000 },
      ]),
    ).toEqual({
      breakdown: "1,200 thumbnails and 300 preview images",
      headline: "1,500 files, 15.00 MB",
    });
  });
});
