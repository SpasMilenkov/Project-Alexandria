import type { StatsBucket } from "@/enums";

import { api } from "./client";

export interface JobStatusCount {
  status: number;
  count: number;
}

export interface PlaylistRatePoint {
  bucketStart: string; // ISO
  total: number;
  failed: number;
  failureRate: number;
}

export interface PlaylistDurationStats {
  avgMinutes: number;
  p50Minutes: number;
  p90Minutes: number;
  sampleCount: number;
}

export interface PlaylistOverviewResponse {
  statusCounts: JobStatusCount[];
  duration: PlaylistDurationStats | null;
}

export interface PlaylistTrendParams {
  from: string;
  to: string;
  bucket: StatsBucket;
}

export interface PlaylistTrendResponse {
  from: string;
  to: string;
  bucket: number;
  failureRate: PlaylistRatePoint[];
}

export const playlistStatsApi = {
  getOverview: (): Promise<PlaylistOverviewResponse> =>
    api.get<PlaylistOverviewResponse>("/admin/playlists/overview"),

  getTrend: (params: PlaylistTrendParams): Promise<PlaylistTrendResponse> =>
    api.get<PlaylistTrendResponse>("/admin/playlists/trend", {
      params,
    }),
};
