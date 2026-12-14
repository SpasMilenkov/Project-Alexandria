import type { StatsBucket } from "@/enums";

import { api } from "./client";

export interface PreviewKindTotals {
  kind: number; // 0 = Thumbnail, 1 = Preview
  count: number;
  totalSizeBytes: number;
}

export interface PreviewsOverviewResponse {
  byKind: PreviewKindTotals[];
}

// Backend JobType ordinals for the preview workers
export const PREVIEW_JOB_TYPE = { DocumentPreview: 1, MediaPreview: 2 } as const;
export type PreviewJobType = (typeof PREVIEW_JOB_TYPE)[keyof typeof PREVIEW_JOB_TYPE];

export interface JobStatusCount {
  status: number;
  count: number;
}

export interface PreviewJobDurationStats {
  avgMinutes: number;
  p50Minutes: number;
  p90Minutes: number;
  sampleCount: number;
}

export interface PreviewJobOverviewResponse {
  statusCounts: JobStatusCount[];
  duration: PreviewJobDurationStats | null;
}

export interface PreviewJobRatePoint {
  bucketStart: string; // ISO
  total: number;
  failed: number;
  failureRate: number;
}

export interface PreviewJobTrendParams {
  from: string;
  to: string;
  bucket: StatsBucket;
  type?: PreviewJobType;
}

export interface PreviewJobTrendResponse {
  from: string;
  to: string;
  bucket: number;
  failureRate: PreviewJobRatePoint[];
}

export const previewsStatsApi = {
  getOverview: (): Promise<PreviewsOverviewResponse> =>
    api.get<PreviewsOverviewResponse>("/admin/previews/overview"),

  getJobOverview: (type?: PreviewJobType): Promise<PreviewJobOverviewResponse> =>
    api.get<PreviewJobOverviewResponse>("/admin/previews/job-overview", {
      params: type === undefined ? {} : { type },
    }),

  getJobTrend: (params: PreviewJobTrendParams): Promise<PreviewJobTrendResponse> =>
    api.get<PreviewJobTrendResponse>("/admin/previews/job-trend", {
      params,
    }),
};
