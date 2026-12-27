import type { StreamHistoryResponse } from "@/api/streaming";

import { formatPlaybackTime } from "@/utils/date-formatters";

/** The line under a title: who made it, or how far a video got. */
export const historySubtitle = (entry: StreamHistoryResponse): string => {
  if (!entry.isVideo) return entry.artist || entry.album || "Unknown artist";
  if (entry.hasFinished || entry.positionSeconds <= 0) return "Video";

  return `Video · stopped at ${formatPlaybackTime(entry.positionSeconds)}`;
};
