import { defineMutation, useMutation, useQueryCache } from "@pinia/colada";

import { type RestoreTrashRequest, trashApi } from "@/api/trash";
import { invalidatePlaylistTracks } from "@/mutations/files";
import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";
import { FILES_QUERY_KEYS } from "@/queries/files";
import { invalidateTrash } from "@/queries/trash";

export const restoreTrash = defineMutation(() => {
  const queryCache = useQueryCache();

  return useMutation({
    mutation: (request: RestoreTrashRequest) => trashApi.restore(request),
    onSettled() {
      queryCache.invalidateQueries({ key: FILES_QUERY_KEYS.root });
      queryCache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root });
      invalidatePlaylistTracks(queryCache);
      invalidateTrash(queryCache);
    },
  });
});
