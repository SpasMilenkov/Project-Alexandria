import type { AddPlaylistSongsResponse } from "@/api/playlist";

import { quoted } from "@/features/toast/format";
import { formatCount } from "@/utils/count";

export interface SongSelection {
  fileIds: string[];
  directoryIds: string[];
}

export const isSongFile = (file: { mimeType: string }): boolean =>
  file.mimeType.toLowerCase().startsWith("audio/");

const describeSkipped = (result: AddPlaylistSongsResponse): string | undefined => {
  const parts: string[] = [];

  if (result.alreadyInPlaylistCount > 0) {
    const verb = result.alreadyInPlaylistCount === 1 ? "was" : "were";
    parts.push(`${formatCount(result.alreadyInPlaylistCount, "song")} ${verb} already there.`);
  }

  if (result.notReadyCount > 0) {
    const verb = result.notReadyCount === 1 ? "isn't" : "aren't";
    parts.push(`${formatCount(result.notReadyCount, "song")} ${verb} ready to stream yet.`);
  }

  return parts.length > 0 ? parts.join(" ") : undefined;
};

/** Toast wording for an add, naming every song that was left out and why. */
export const describeAddedSongs = (result: AddPlaylistSongsResponse, playlistName: string) => ({
  title:
    result.addedCount > 0
      ? `Added ${formatCount(result.addedCount, "song")} to ${quoted(playlistName)}`
      : `Nothing new to add to ${quoted(playlistName)}`,
  description: describeSkipped(result),
});
