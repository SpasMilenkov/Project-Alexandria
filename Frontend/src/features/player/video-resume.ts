import type { MediaFileDto, StreamHistoryResponse } from "@/api/streaming";

export interface VideoResumeCandidate {
  file: MediaFileDto;
  positionSeconds: number | null;
}

// Mirrors the engine's resume window: a few seconds in counts as not started.
const MIN_RESUME_SECONDS = 5;

export const isResumable = (entry: StreamHistoryResponse): boolean =>
  entry.positionSeconds > MIN_RESUME_SECONDS && !entry.hasFinished;

// History rows carry no playable file, so only videos present in the loaded library page qualify.
export const resumeCandidates = (
  recentEntries: StreamHistoryResponse[],
  files: MediaFileDto[],
  limit: number,
): VideoResumeCandidate[] => {
  const byId = new Map(files.map((file) => [file.fileId, file]));
  const candidates: VideoResumeCandidate[] = [];

  for (const entry of recentEntries) {
    if (candidates.length >= limit) break;

    const file = byId.get(entry.fileId);
    if (file && isResumable(entry)) {
      candidates.push({ file, positionSeconds: entry.positionSeconds });
    }
  }

  return candidates;
};
