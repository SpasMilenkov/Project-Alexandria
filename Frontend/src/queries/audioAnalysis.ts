import { defineQueryOptions } from "@pinia/colada";

import { audioAnalysisApi } from "@/api/audioAnalysis";

export const INTEGRATIONS_QUERY_KEYS = {
  batches: (limit: number | null) => [...INTEGRATIONS_QUERY_KEYS.root, "batches", limit],
  duration: () => [...INTEGRATIONS_QUERY_KEYS.root, "duration"],
  failureRate: (from: string, to: string, bucket: string) => [
    ...INTEGRATIONS_QUERY_KEYS.root,
    "failure-rate",
    from,
    to,
    bucket,
  ],
  failures: (page: number, pageSize: number) => [
    ...INTEGRATIONS_QUERY_KEYS.root,
    "failures",
    page,
    pageSize,
  ],
  file: (fileId: string) => [...INTEGRATIONS_QUERY_KEYS.root, "file", fileId],
  queueDepth: () => [...INTEGRATIONS_QUERY_KEYS.root, "queue-depth"],
  root: ["audio-analysis"] as const,
  stuck: () => [...INTEGRATIONS_QUERY_KEYS.root, "stuck"],
};

export const queueDepth = defineQueryOptions(() => ({
  key: INTEGRATIONS_QUERY_KEYS.queueDepth(),
  query: () => audioAnalysisApi.getQueueDepth(),
  staleTime: 5000,
}));

export const stuck = defineQueryOptions(() => ({
  key: INTEGRATIONS_QUERY_KEYS.stuck(),
  query: () => audioAnalysisApi.getStuck(),
  staleTime: 5000,
}));

export const failureRate = defineQueryOptions(
  (range: { from: string; to: string; bucket: "hour" | "day" }) => ({
    key: INTEGRATIONS_QUERY_KEYS.failureRate(range.from, range.to, range.bucket),
    query: () => audioAnalysisApi.getFailureRate(range.from, range.to, range.bucket),
    placeholderData: (prev) => prev,
    staleTime: 15000,
  }),
);

export const duration = defineQueryOptions(() => ({
  key: INTEGRATIONS_QUERY_KEYS.duration(),
  query: () => audioAnalysisApi.getDuration(),
  staleTime: 15000,
}));

export const batches = defineQueryOptions((limit?: number) => ({
  key: INTEGRATIONS_QUERY_KEYS.batches(limit ?? null),
  query: () => audioAnalysisApi.getBatches(limit),
  staleTime: 10000,
}));

export const analysisFailures = defineQueryOptions((query: { page: number; pageSize: number }) => ({
  key: INTEGRATIONS_QUERY_KEYS.failures(query.page, query.pageSize),
  placeholderData: (prev) => prev,
  query: () => audioAnalysisApi.getFailures(query.page, query.pageSize),
  staleTime: 10000,
}));

export const getFileAudioAnalysis = defineQueryOptions((fileId: string) => ({
  key: INTEGRATIONS_QUERY_KEYS.file(fileId),
  query: () => audioAnalysisApi.getFileAudioAnalysis(fileId),
}));
