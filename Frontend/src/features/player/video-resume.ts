import type { MediaFileDto, StreamHistoryResponse } from "@/api/streaming";

// A file is only offered or resumed from its saved spot inside this window. A few seconds in
// counts as not started, and the last few as finished.
export const RESUME_MIN_SECONDS = 5;
export const RESUME_CUTOFF_FROM_END = 10;

export interface VideoResumeCandidate {
  file: MediaFileDto;
  positionSeconds: number | null;
}

export const isResumable = (entry: StreamHistoryResponse): boolean =>
  entry.positionSeconds > RESUME_MIN_SECONDS && !entry.hasFinished;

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
