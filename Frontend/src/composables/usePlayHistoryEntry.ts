import { ref } from "vue";

import { type StreamHistoryResponse, streamingApi } from "@/api/streaming";
import { useAppToast } from "@/composables/useAppToast";
import { quoted } from "@/features/toast/format";
import { usePlayerStore } from "@/stores/stream-player";
import { logger } from "@/utils/logger";

/**
 * Plays entries of the playback history. All rows have to share one instance, because the file is
 * fetched first and a slow answer must not replace what was pressed after it.
 */
export const usePlayHistoryEntry = () => {
  const player = usePlayerStore();
  const toast = useAppToast("playback");

  const startingId = ref<string | null>(null);
  let latestPress = 0;

  const play = async (entry: StreamHistoryResponse) => {
    latestPress += 1;
    const press = latestPress;

    if (player.activeFile?.fileId === entry.fileId) {
      startingId.value = null;
      void player.togglePlay();
      return;
    }

    startingId.value = entry.id;
    try {
      const file = await streamingApi.getStreamingFile(entry.fileId);

      if (press !== latestPress) return;

      if (file) {
        void player.playNow([file]);
      } else {
        toast.warning(
          `Couldn't play ${quoted(entry.title)}`,
          "The file was deleted or isn't converted for streaming.",
        );
      }
    } catch (error) {
      if (press !== latestPress) {
        logger.debug("A history entry that is no longer wanted failed to load", error);
        return;
      }

      toast.error(`Couldn't play ${quoted(entry.title)}`, error, { retry: () => play(entry) });
    } finally {
      if (press === latestPress) startingId.value = null;
    }
  };

  return { play, startingId };
};
