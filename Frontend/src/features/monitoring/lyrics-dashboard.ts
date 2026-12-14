import {
  LYRICS_PROVIDER,
  LYRICS_STATUS,
  type LyricsProviderBreakdownRow,
  type LyricsRatePoint,
  type LyricsStatusCount,
} from "@/api/lyricsStats";
import { type QueueCounts, pointsByBucket } from "@/features/monitoring/job-dashboard";

// Checked as a set against light and dark surfaces. The light amber sits under 3:1 on white,
// so every place that uses it also prints the counts.
export const lyricsColors = (dark: boolean) =>
  dark
    ? { failed: "#dc3c3d", found: "#338ced", noMatch: "#cd9100", waiting: "#84b9f3" }
    : { failed: "#dc3c3d", found: "#257de0", noMatch: "#d69c00", waiting: "#84b9f3" };

const countOf = (counts: LyricsStatusCount[], status: number) =>
  counts.find((entry) => entry.status === status)?.count ?? 0;

export const lyricsQueue = (counts: LyricsStatusCount[]): QueueCounts => ({
  running: countOf(counts, LYRICS_STATUS.Fetching),
  waiting: countOf(counts, LYRICS_STATUS.PendingFetch),
});

export interface LyricsLibrary {
  found: number;
  waiting: number;
  failed: number;
  noMatch: number;
}

/** Every tracked song by where its lookup stands. */
export const lyricsLibrary = (counts: LyricsStatusCount[]): LyricsLibrary => ({
  failed: countOf(counts, LYRICS_STATUS.FetchFailed),
  found: countOf(counts, LYRICS_STATUS.Fetched),
  noMatch: countOf(counts, LYRICS_STATUS.NoMatch),
  waiting: countOf(counts, LYRICS_STATUS.PendingFetch) + countOf(counts, LYRICS_STATUS.Fetching),
});

export interface OutcomeSeries {
  starts: number[];
  found: number[];
  noMatch: number[];
  failed: number[];
}

/** Finished lookups per bucket split by outcome, with quiet buckets as zeros. */
export const outcomeSeries = (points: LyricsRatePoint[], starts: number[]): OutcomeSeries => {
  const byStart = pointsByBucket(points);

  return {
    failed: starts.map((start) => byStart.get(start)?.failed ?? 0),
    found: starts.map((start) => byStart.get(start)?.fetched ?? 0),
    noMatch: starts.map((start) => {
      const point = byStart.get(start);

      return point ? Math.max(0, point.total - point.fetched - point.failed) : 0;
    }),
    starts,
  };
};

const PROVIDER_LABELS: Record<number, string> = {
  [LYRICS_PROVIDER.LrclibPublic]: "LRCLIB (public)",
  [LYRICS_PROVIDER.LrclibLocal]: "LRCLIB (local)",
  [LYRICS_PROVIDER.Musicxmatch]: "Musixmatch",
  [LYRICS_PROVIDER.Manual]: "Manual import",
};

export interface ProviderRow {
  label: string;
  total: number;
  failed: number;
}

/**
 * Songs per lyrics source, largest first. Songs still waiting or without a match have no
 * source yet, so that group is left out.
 */
export const providerRows = (rows: LyricsProviderBreakdownRow[]): ProviderRow[] =>
  rows
    .filter((row) => row.provider !== LYRICS_PROVIDER.None && row.total > 0)
    .sort((a, b) => b.total - a.total)
    .map((row) => ({
      failed: row.failed,
      label: PROVIDER_LABELS[row.provider] ?? `Source ${row.provider}`,
      total: row.total,
    }));
