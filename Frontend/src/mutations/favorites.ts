import { defineMutation, useMutation, useQueryCache } from "@pinia/colada";

import { type SetFavoritesRequest, favoritesApi } from "@/api/favorites";
import { invalidateFileFavorites } from "@/mutations/files";
import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";

export const setFavorites = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: (request: SetFavoritesRequest) => favoritesApi.setFavorites(request),
    onSettled(_data, _error, { directoryIds, fileIds }) {
      if (fileIds.length > 0) invalidateFileFavorites(queryCache, fileIds);
      if (directoryIds.length > 0) {
        queryCache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root });
      }
    },
  });
});
