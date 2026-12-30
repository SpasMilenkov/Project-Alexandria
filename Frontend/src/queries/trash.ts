import { type QueryCache, defineQueryOptions } from "@pinia/colada";

import { type TrashContentsRequest, type TrashRequest, trashApi } from "@/api/trash";

export const TRASH_QUERY_KEYS = {
  contents: ({ directoryId, page, pageSize }: TrashContentsRequest) => [
    ...TRASH_QUERY_KEYS.root,
    "contents",
    directoryId,
    page,
    pageSize,
  ],
  list: ({ nameContains, deletedAfter, page, pageSize }: TrashRequest) => [
    ...TRASH_QUERY_KEYS.root,
    "list",
    nameContains ?? null,
    deletedAfter ?? null,
    page,
    pageSize,
  ],
  root: ["trash"] as const,
};

export const trashList = defineQueryOptions((request: TrashRequest) => ({
  key: TRASH_QUERY_KEYS.list(request),
  query: () => trashApi.getTrash(request),
  staleTime: 30_000,
}));

export const trashContents = defineQueryOptions((request: TrashContentsRequest) => ({
  key: TRASH_QUERY_KEYS.contents(request),
  query: () => trashApi.getContents(request),
  staleTime: 30_000,
}));

export const invalidateTrash = (queryCache: QueryCache) => {
  queryCache.invalidateQueries({ key: TRASH_QUERY_KEYS.root });
};
