import { defineMutation, useMutation, useQueryCache } from "@pinia/colada";

import { fileApi } from "@/api/file";
import { type RestoreTrashRequest, type RestoredItem, trashApi } from "@/api/trash";
import { NOTHING_RESTORED } from "@/features/trash/restored";
import { invalidatePlaylistTracks } from "@/mutations/files";
import { ACTIVITY_QUERY_KEYS } from "@/queries/activities";
import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";
import { FILES_QUERY_KEYS } from "@/queries/files";
import { invalidateTrash } from "@/queries/trash";

export type AuditRestoreTarget =
  | { kind: "file"; fileId: string }
  | { kind: "directory"; directoryId: string }
  | { kind: "version"; fileId: string; versionId: string };

// The server leaves out what it can't bring back instead of failing.
const restoreItem = async (request: RestoreTrashRequest): Promise<RestoredItem> => {
  const [restored] = await trashApi.restore(request);
  if (!restored) throw new Error(NOTHING_RESTORED);

  return restored;
};

// Null for a version, because the server doesn't say what its file is called now.
const runRestore = async (target: AuditRestoreTarget): Promise<RestoredItem | null> => {
  if (target.kind === "file") return restoreItem({ directoryIds: [], fileIds: [target.fileId] });

  if (target.kind === "directory")
    return restoreItem({ directoryIds: [target.directoryId], fileIds: [] });

  await fileApi.restoreVersion(target.versionId);

  return null;
};

// Restores from a history row. The restore writes its own audit row, so the history goes
// stale together with the explorer listings.
export const restoreFromAudit = defineMutation(() => {
  const queryCache = useQueryCache();

  return useMutation({
    mutation: runRestore,
    onSettled() {
      queryCache.invalidateQueries({ key: FILES_QUERY_KEYS.root });
      queryCache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root });
      queryCache.invalidateQueries({ key: ACTIVITY_QUERY_KEYS.root });
      invalidatePlaylistTracks(queryCache);
      invalidateTrash(queryCache);
    },
  });
});
