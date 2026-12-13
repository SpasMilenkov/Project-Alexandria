import type { PreviewJobRatePoint, PreviewKindTotals } from "@/api/previewsStats";

import { pointsByBucket } from "@/features/monitoring/job-dashboard";
import { formatNumber } from "@/utils/count";
import { formatBytes } from "@/utils/size";

export interface ThroughputSeries {
  starts: number[];
  media: number[];
  documents: number[];
  failed: number[];
}

/** Finished jobs per bucket for each worker, with both workers' failures stacked on top. */
export const throughputSeries = (
  media: PreviewJobRatePoint[],
  documents: PreviewJobRatePoint[],
  starts: number[],
): ThroughputSeries => {
  const mediaByBucket = pointsByBucket(media);
  const documentsByBucket = pointsByBucket(documents);

  const succeeded = (point: PreviewJobRatePoint | undefined) =>
    point ? point.total - point.failed : 0;

  return {
    documents: starts.map((start) => succeeded(documentsByBucket.get(start))),
    failed: starts.map(
      (start) =>
        (mediaByBucket.get(start)?.failed ?? 0) + (documentsByBucket.get(start)?.failed ?? 0),
    ),
    media: starts.map((start) => succeeded(mediaByBucket.get(start))),
    starts,
  };
};

const PREVIEW_KIND = { Preview: 1, Thumbnail: 0 } as const;

export interface StoredSummary {
  headline: string;
  breakdown: string;
}

/** A quiet note on what is stored; the Storage page owns the detail. */
export const storedSummary = (byKind: PreviewKindTotals[]): StoredSummary => {
  const total = byKind.reduce((sum, entry) => sum + entry.count, 0);
  const bytes = byKind.reduce((sum, entry) => sum + entry.totalSizeBytes, 0);
  const thumbnails = byKind.find((entry) => entry.kind === PREVIEW_KIND.Thumbnail)?.count ?? 0;
  const previews = byKind.find((entry) => entry.kind === PREVIEW_KIND.Preview)?.count ?? 0;

  return {
    breakdown: `${formatNumber(thumbnails)} thumbnails and ${formatNumber(previews)} preview images`,
    headline: `${formatNumber(total)} files, ${formatBytes(bytes)}`,
  };
};
