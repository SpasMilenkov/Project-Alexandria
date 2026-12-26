import type { PaginatedResponse } from "@/api/directory";
import type { EnrichmentFailureReason } from "@/enums";

import { api } from "@/api/client";

export interface EnrichmentQueueDepthRow {
  backbone: string;
  // Linked JobStatus name (Queued/Processing/Partial/Ready/Failed/...).
  status: string;
  count: number;
}

export interface EnrichmentStuckRow {
  fileId: string;
  batchId: string;
  backbone: string;
  createdAt: string;
}

export interface EnrichmentFailureRatePoint {
  bucket: string;
  backbone: string;
  failed: number;
  succeeded: number;
  total: number;
  failureRate: number;
}

export interface EnrichmentDurationRow {
  backbone: string;
  averageSeconds: number;
  medianSeconds: number;
  maxSeconds: number;
}

export interface EnrichmentBatchRow {
  id: string;
  backbone: string;
  status: string;
  dispatchedAt: string | null;
  completedAt: string | null;
  createdAt: string;
  filesSucceeded: number;
  filesFailed: number;
  filesTotal: number;
}

// A file whose newest analysis attempt failed.
export interface EnrichmentFailure {
  fileId: string;
  jobId: string;
  backbone: string;
  reason: EnrichmentFailureReason;
  errorDetail: string | null;
  failedAttempts: number;
  lastAttemptAt: string;
  // Null when only a requeue will try the file again.
  nextAttemptAt: string | null;
}

export interface EnrichmentFailureReasonCount {
  reason: EnrichmentFailureReason;
  count: number;
}

export interface EnrichmentFailuresResponse {
  failures: PaginatedResponse<EnrichmentFailure>;
  // These two cover every page.
  reasons: EnrichmentFailureReasonCount[];
  needsRequeueCount: number;
  maxAttempts: number;
}

export type EnrichmentBucket = "hour" | "day";

export interface EnrichmentRowDto {
  analyzer: string;
  version: string;
  payload: Record<string, unknown>;
  createdAt: string;
}

export interface EnrichmentBatchAttemptDto {
  batchId: string;
  batchStatus: string;
  // Linked JobStatus name (Queued/Processing/Partial/Ready/Failed/...).
  fileStatus: string;
  errorDetail: string | null;
  createdAt: string;
}

export interface GetFileAudioAnalysisResponse {
  fileId: string;
  enrichments: EnrichmentRowDto[];
  // The genre each predicted label is filed under, by label.
  genreParents: Record<string, string>;
  batches: EnrichmentBatchAttemptDto[];
}

export const audioAnalysisApi = {
  getQueueDepth: (): Promise<EnrichmentQueueDepthRow[]> =>
    api.get<EnrichmentQueueDepthRow[]>("/admin/enrichment/queue-depth"),

  getStuck: (): Promise<EnrichmentStuckRow[]> =>
    api.get<EnrichmentStuckRow[]>("/admin/enrichment/stuck"),

  getFailureRate: (
    from: string,
    to: string,
    bucket: EnrichmentBucket,
  ): Promise<EnrichmentFailureRatePoint[]> =>
    api.get<EnrichmentFailureRatePoint[]>("/admin/enrichment/failure-rate", {
      params: { from, to, bucket },
    }),

  getDuration: (): Promise<EnrichmentDurationRow[]> =>
    api.get<EnrichmentDurationRow[]>("/admin/enrichment/duration"),

  getBatches: (limit?: number): Promise<EnrichmentBatchRow[]> =>
    api.get<EnrichmentBatchRow[]>("/admin/enrichment/batches", {
      params: limit === undefined ? {} : { limit },
    }),

  getFailures: (page: number, pageSize: number): Promise<EnrichmentFailuresResponse> =>
    api.get<EnrichmentFailuresResponse>("/admin/enrichment/failures", {
      params: { page, pageSize },
    }),

  getFileAudioAnalysis: (fileId: string): Promise<GetFileAudioAnalysisResponse> =>
    api.get<GetFileAudioAnalysisResponse>(`/files/${fileId}/enrichment`),
};
