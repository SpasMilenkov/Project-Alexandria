import type { EnrichmentFailure } from "@/api/audioAnalysis";

import { EnrichmentFailureReason } from "@/enums";
import { formatCount } from "@/utils/count";
import { formatTimeAgo } from "@/utils/date-formatters";

interface ReasonText {
  description: string;
  label: string;
}

const REASONS: Record<EnrichmentFailureReason, ReasonText> = {
  [EnrichmentFailureReason.TimedOut]: {
    description: "The analysis didn't finish in time",
    label: "timed out",
  },
  [EnrichmentFailureReason.NoResult]: {
    description: "The analysis ended without a result for this file",
    label: "without a result",
  },
  [EnrichmentFailureReason.ModelUnavailable]: {
    description: "The audio model didn't load, or stopped midway",
    label: "stopped by the audio model",
  },
  [EnrichmentFailureReason.AnalysisFailed]: {
    description: "The audio couldn't be read or analyzed",
    label: "couldn't be analyzed",
  },
};

/** Follows a count, as in "12 timed out". */
export const reasonLabel = (reason: EnrichmentFailureReason) => REASONS[reason].label;

export const reasonDescription = (reason: EnrichmentFailureReason) => REASONS[reason].description;

/** How often the file was tried and what happens next. */
export const attemptLabel = (
  failure: EnrichmentFailure,
  maxAttempts: number,
  now = Date.now(),
): string => {
  const { failedAttempts, nextAttemptAt } = failure;

  if (nextAttemptAt === null) {
    if (failedAttempts >= maxAttempts) {
      return `Gave up after ${formatCount(failedAttempts, "try", "tries")}`;
    }
    return `${formatCount(failedAttempts, "try", "tries")}, won't retry on its own`;
  }

  const tries = `Try ${failedAttempts} of ${maxAttempts}`;

  // The server looks for due files every few minutes, so a time just past is still to come.
  if (new Date(nextAttemptAt).getTime() <= now) return `${tries}, retries soon`;

  return `${tries}, retries ${formatTimeAgo(nextAttemptAt, { now, rounding: "nearest" })}`;
};
