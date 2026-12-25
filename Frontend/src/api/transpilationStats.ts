import type { StatsBucket } from "@/enums";
import type { JobStatusCount } from "@/types/job-status-count";

import { api } from "./client";

export interface TranspilationRatePoint {
  bucketStart: string; // ISO
  total: number;
  failed: number;
  failureRate: number;
}

export interface TranspilationDurationStats {
  avgMinutes: number;
  p50Minutes: number;
  p90Minutes: number;
  sampleCount: number;
}

export interface TranspilationOverviewResponse {
  statusCounts: JobStatusCount[];
  duration: TranspilationDurationStats | null;
}

export interface TranspilationTrendParams {
  from: string;
  to: string;
  bucket: StatsBucket;
}

export interface TranspilationTrendResponse {
  from: string;
  to: string;
  bucket: number;
  failureRate: TranspilationRatePoint[];
}

export const transpilationStatsApi = {
  getOverview: (): Promise<TranspilationOverviewResponse> =>
    api.get<TranspilationOverviewResponse>("/admin/transpilation/overview"),

  getTrend: (params: TranspilationTrendParams): Promise<TranspilationTrendResponse> =>
    api.get<TranspilationTrendResponse>("/admin/transpilation/trend", {
      params,
    }),
};
