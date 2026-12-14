import { describe, expect, it } from "vitest";

import { LYRICS_PROVIDER, LYRICS_STATUS } from "@/api/lyricsStats";
import { bucketStarts } from "@/features/monitoring/job-dashboard";
import {
  lyricsLibrary,
  lyricsQueue,
  outcomeSeries,
  providerRows,
} from "@/features/monitoring/lyrics-dashboard";

const COUNTS = [
  { count: 3, status: LYRICS_STATUS.PendingFetch },
  { count: 1, status: LYRICS_STATUS.Fetching },
  { count: 40, status: LYRICS_STATUS.Fetched },
  { count: 2, status: LYRICS_STATUS.FetchFailed },
  { count: 9, status: LYRICS_STATUS.NoMatch },
];

describe("lyricsQueue", () => {
  it("splits waiting lookups from running ones", () => {
    expect(lyricsQueue(COUNTS)).toEqual({ running: 1, waiting: 3 });
  });
});

describe("lyricsLibrary", () => {
  it("counts a running lookup as still waiting for an answer", () => {
    expect(lyricsLibrary(COUNTS)).toEqual({ failed: 2, found: 40, noMatch: 9, waiting: 4 });
  });
});

describe("outcomeSeries", () => {
  it("derives no-match from what was neither found nor failed", () => {
    const starts = bucketStarts(
      Date.parse("2026-12-12T09:00:00Z"),
      Date.parse("2026-12-12T11:00:00Z"),
      "hour",
    );

    expect(
      outcomeSeries(
        [{ bucketStart: "2026-12-12T10:00:00Z", failed: 1, fetched: 5, total: 8 }],
        starts,
      ),
    ).toEqual({ failed: [0, 1], found: [0, 5], noMatch: [0, 2], starts });
  });
});

describe("providerRows", () => {
  it("leaves out songs without a source and puts the biggest source first", () => {
    expect(
      providerRows([
        { failed: 5, provider: LYRICS_PROVIDER.None, total: 30 },
        { failed: 0, provider: LYRICS_PROVIDER.Manual, total: 2 },
        { failed: 1, provider: LYRICS_PROVIDER.LrclibPublic, total: 50 },
      ]),
    ).toEqual([
      { failed: 1, label: "LRCLIB (public)", total: 50 },
      { failed: 0, label: "Manual import", total: 2 },
    ]);
  });
});
