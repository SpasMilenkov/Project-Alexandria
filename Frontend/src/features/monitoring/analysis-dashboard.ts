import type {
  EnrichmentDurationRow,
  EnrichmentFailureRatePoint,
  EnrichmentQueueDepthRow,
} from "@/api/audioAnalysis";

import {
  type JobRatePoint,
  type QueueCounts,
  formatSeconds,
} from "@/features/monitoring/job-dashboard";

// Fixed order, so a model keeps its place and colour whichever one is switched on.
const BACKBONE_ORDER = ["Effnet", "Maest"];

const BACKBONE_LABELS: Record<string, string> = { Effnet: "Effnet", Maest: "MAEST" };

export const backboneLabel = (backbone: string) => BACKBONE_LABELS[backbone] ?? backbone;

// Validated with the failure red for colour-blind and normal separation on both surfaces.
const BACKBONE_COLORS: Record<"light" | "dark", Record<string, string>> = {
  dark: { Effnet: "#338ced", Maest: "#00a888" },
  light: { Effnet: "#257de0", Maest: "#00b894" },
};

export const FAILED_COLOR = "#dc3c3d";

export const backboneColor = (backbone: string, dark: boolean) => {
  const colors = dark ? BACKBONE_COLORS.dark : BACKBONE_COLORS.light;

  return colors[backbone] ?? colors.Effnet;
};

const orderOf = (backbone: string) => {
  const index = BACKBONE_ORDER.indexOf(backbone);

  return index === -1 ? BACKBONE_ORDER.length : index;
};

/**
 * The models that have any work on record. The settings pick one model at a time, so a
 * model that never ran gets no card.
 */
export const activeBackbones = (...sources: { backbone: string }[][]): string[] => {
  const seen = new Set(sources.flat().map((row) => row.backbone));

  return [...seen].sort((a, b) => orderOf(a) - orderOf(b) || a.localeCompare(b));
};

// A file asked to stop is still holding the worker until it does, so it counts as running.
export const backboneQueue = (rows: EnrichmentQueueDepthRow[], backbone: string): QueueCounts => {
  const countOf = (status: string) =>
    rows
      .filter((row) => row.backbone === backbone && row.status === status)
      .reduce((sum, row) => sum + row.count, 0);

  return {
    running: countOf("Processing") + countOf("CancellationRequested"),
    waiting: countOf("Queued"),
  };
};

/** One model's points in the shape every job dashboard shares. */
export const backbonePoints = (
  points: EnrichmentFailureRatePoint[],
  backbone: string,
): JobRatePoint[] =>
  points
    .filter((point) => point.backbone === backbone)
    .map((point) => ({ bucketStart: point.bucket, failed: point.failed, total: point.total }));

// The server keeps the median and the maximum per model, over every analysis it has finished.
export const analysisTiming = (row: EnrichmentDurationRow | undefined): string => {
  if (!row) return "No finished analyses yet.";

  return `A file usually takes ${formatSeconds(row.medianSeconds)}; the longest took ${formatSeconds(row.maxSeconds)}.`;
};
