import { useQueryCache } from "@pinia/colada";

import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";
import { FILES_QUERY_KEYS } from "@/queries/files";
import { STATUS_QUERY_KEYS } from "@/queries/status";

/** Reloads everything a change to the library can touch: file lists, folders and storage use. */
export const useLibraryRefresh = () => {
  const cache = useQueryCache();

  return () =>
    Promise.allSettled([
      cache.invalidateQueries({ key: FILES_QUERY_KEYS.root }),
      cache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root }),
      cache.invalidateQueries({ key: STATUS_QUERY_KEYS.myStorage() }),
    ]);
};
