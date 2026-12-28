import { type QueryCache, defineMutation, useMutation, useQueryCache } from "@pinia/colada";

import { type BulkUpdateFileMetadataRequest, type FileResult, fileApi } from "@/api/file";
import { INTEGRATIONS_QUERY_KEYS } from "@/queries/audioAnalysis";
import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";
import { FILES_QUERY_KEYS } from "@/queries/files";
import { PLAYLIST_QUERY_KEYS } from "@/queries/playlist";
import { STATS_QUERY_KEYS } from "@/queries/stats";
import { STREAMING_QUERY_KEYS } from "@/queries/streaming";
import { TAGS_QUERY_KEYS } from "@/queries/tags";
import { invalidateTrash } from "@/queries/trash";
import { type UpdateFileMetadataSchema } from "@/schemas/file";
import { usePlayerStore } from "@/stores/stream-player";
import { logger } from "@/utils/logger";

/**
 * Invalidates file listings for a specific parent directory.
 * null → root-level listing; string → sub-directory listing.
 * No `exact` so all page/sort variants are hit via prefix match.
 */
const invalidateFileListings = (queryCache: QueryCache, parentId: string | null) => {
  logger.log("Invalidating file listings for parentId", parentId);
  const key =
    parentId === null
      ? [...FILES_QUERY_KEYS.root, "root-sub-files"]
      : [...FILES_QUERY_KEYS.root, "sub-files", parentId];

  queryCache.invalidateQueries({ key });
};

// Folder listings carry subtree sizes, so any change to which files count, or to their current
// version, moves the totals of every folder above them.
const invalidateFolderSizes = (queryCache: QueryCache) => {
  queryCache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root });
};

// Every list that renders artwork carries the cover stamp, so all of them go stale together.
const invalidateCoverQueries = (queryCache: QueryCache, fileId: string) => {
  queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(fileId) });
  queryCache.invalidateQueries({ key: FILES_QUERY_KEYS.root });
  queryCache.invalidateQueries({ key: STREAMING_QUERY_KEYS.root });
  queryCache.invalidateQueries({ key: STATS_QUERY_KEYS.root });
  queryCache.invalidateQueries({ key: ["media-overview"] });
  queryCache.invalidateQueries({ key: ["home", "top-songs"] });
};

export const uploadTrackCover = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ fileId, versionId, file }: { fileId: string; versionId: string; file: File }) =>
      fileApi.uploadVersionCover(fileId, versionId, file),
    onSuccess(data, vars) {
      usePlayerStore().setFileCover(vars.fileId, data.coverUpdatedAt);
    },
    onSettled(_data, _error, vars) {
      invalidateCoverQueries(queryCache, vars.fileId);
    },
  });
});

export const removeTrackCover = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ fileId, versionId }: { fileId: string; versionId: string }) =>
      fileApi.removeVersionCover(fileId, versionId),
    onSuccess(_data, vars) {
      usePlayerStore().setFileCover(vars.fileId, null);
    },
    onSettled(_data, _error, vars) {
      invalidateCoverQueries(queryCache, vars.fileId);
    },
  });
});

// Only what carries the star. The whole files root would also reload the open preview.
export const invalidateFileFavorites = (queryCache: QueryCache, fileIds: string[]) => {
  for (const fileId of fileIds) {
    queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(fileId) });
  }

  queryCache.invalidateQueries({ key: [...FILES_QUERY_KEYS.root, "root-sub-files"] });
  queryCache.invalidateQueries({ key: [...FILES_QUERY_KEYS.root, "sub-files"] });
  queryCache.invalidateQueries({ key: [...FILES_QUERY_KEYS.root, "search-files"] });
};

export const setFileFavorite = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ fileId, isStarred }: { fileId: string; isStarred: boolean }) =>
      fileApi.setFavorite(fileId, isStarred),
    onSuccess(saved) {
      // Written straight into the open details, so the star doesn't flip back until the refetch.
      const key = FILES_QUERY_KEYS.getFile(saved.fileId);
      const detail = queryCache.getQueryData<FileResult>(key);

      if (detail) queryCache.setQueryData(key, { ...detail, isStarred: saved.isStarred });
    },
    onSettled(_data, _error, { fileId }) {
      invalidateFileFavorites(queryCache, [fileId]);
    },
  });
});

// A playlist lists its tracks with their title, artist and album and marks the ones in the
// trash, and which playlists hold a file is not known here.
export const invalidatePlaylistTracks = (queryCache: QueryCache) => {
  queryCache.invalidateQueries({ key: [...PLAYLIST_QUERY_KEYS.root, "detail"] });
};

export const updateFileMetadata = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: (data: UpdateFileMetadataSchema) => fileApi.updateFileMetadata(data),
    onSettled(_: any, __: any, data: UpdateFileMetadataSchema) {
      // Only the detail view and the listing that shows its name are stale.
      queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(data.id) });
      // Title/Artist edits show up in the file drawer's audio-analysis panel.
      queryCache.invalidateQueries({
        exact: true,
        key: INTEGRATIONS_QUERY_KEYS.file(data.id),
      });
      // Artist/Album/Title edits show up in the streaming grid and track page.
      queryCache.invalidateQueries({
        exact: true,
        key: STREAMING_QUERY_KEYS.streamingFile(data.id),
      });
      // directoryId of the file is not tracked here, so we invalidate all listings.
      // If you add originId to this mutation's params you can narrow this down.
      queryCache.invalidateQueries({ key: FILES_QUERY_KEYS.root });
      queryCache.invalidateQueries({ key: STREAMING_QUERY_KEYS.root });
      invalidatePlaylistTracks(queryCache);
    },
  });
});

export const bulkUpdateFileMetadata = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: (data: BulkUpdateFileMetadataRequest) => fileApi.bulkUpdateFileMetadata(data),
    onSettled() {
      // Bulk edits land on grid subtitles and track pages; narrow per-file
      // invalidation happens on the next read via stale queries.
      queryCache.invalidateQueries({ key: FILES_QUERY_KEYS.root });
      queryCache.invalidateQueries({ key: STREAMING_QUERY_KEYS.root });
      invalidatePlaylistTracks(queryCache);
    },
  });
});

export const autoTagFile = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: (fileId: string) => fileApi.autoTagFile(fileId),
    onSettled(_: any, __: any, fileId: string) {
      // Tags are derived asynchronously by the worker; invalidate so the drawer's
      // tag list and the file detail refresh once the enrichment lands.
      queryCache.invalidateQueries({ exact: true, key: TAGS_QUERY_KEYS.getTagsForFile(fileId) });
      queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(fileId) });
    },
  });
});

export const deleteFiles = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({
      ids,
      hardDelete,
      //oxlint-disable-next-line no-unused-vars
      directoryId,
    }: {
      ids: string[];
      hardDelete?: boolean;
      directoryId?: string;
    }) => fileApi.deleteFiles(ids, hardDelete),
    onSettled(
      _: any,
      __: any,
      { hardDelete, directoryId }: { ids: string[]; hardDelete?: boolean; directoryId?: string },
    ) {
      invalidateFileListings(queryCache, directoryId ?? null);
      invalidateFolderSizes(queryCache);
      invalidatePlaylistTracks(queryCache);
      invalidateTrash(queryCache);

      if (!hardDelete) {
        queryCache.invalidateQueries({ key: [...FILES_QUERY_KEYS.root, "search-files"] });
      }
    },
  });
});

export const copyFiles = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({
      fileIds,
      destinationId,
    }: {
      fileIds: string[];
      destinationId: string | null;
      originId: string | null;
    }) => fileApi.copyFiles(fileIds, destinationId),
    onSettled(
      _: any,
      __: any,
      {
        destinationId,
      }: { fileIds: string[]; destinationId: string | null; originId: string | null },
    ) {
      // Origin is unchanged — only the destination gains new entries.
      invalidateFileListings(queryCache, destinationId);
      invalidateFolderSizes(queryCache);
    },
  });
});

export const moveFiles = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({
      fileIds,
      destinationId,
      // oxlint-disable-next-line no-unused-vars
      originId,
    }: {
      fileIds: string[];
      destinationId: string | null;
      originId: string | null;
    }) => fileApi.moveFiles(fileIds, destinationId),

    onSettled(_data, _error, { originId, destinationId }) {
      const originKey =
        originId === null
          ? [...FILES_QUERY_KEYS.root, "root-sub-files"]
          : [...FILES_QUERY_KEYS.root, "sub-files", originId];

      logger.log("originId:", originId);
      logger.log("origin key:", originKey);
      logger.log("cache entries:", queryCache.getQueryData(originKey));

      invalidateFileListings(queryCache, originId);
      invalidateFileListings(queryCache, destinationId);
      invalidateFolderSizes(queryCache);
    },
  });
});

export const restoreFiles = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: (fileIds: string[]) => fileApi.restoreFiles(fileIds),
    onSettled() {
      // We don't know which directories these files were restored to,
      // so we must do a broad invalidation here.
      queryCache.invalidateQueries({ key: FILES_QUERY_KEYS.root });
      invalidateFolderSizes(queryCache);
      invalidatePlaylistTracks(queryCache);
      invalidateTrash(queryCache);
    },
  });
});

export const deleteVersion = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ versionId }: { fileId: string; versionId: string }) =>
      fileApi.deleteFileVersion(versionId),
    onSettled(_: any, __: any, { fileId }: { fileId: string }) {
      queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(fileId) });
      queryCache.invalidateQueries({
        key: [...FILES_QUERY_KEYS.root, "versions-for-file", fileId],
      });
      // Deleting the only version moves the file to the trash.
      invalidatePlaylistTracks(queryCache);
      invalidateTrash(queryCache);
    },
  });
});

export const changeActiveVersion = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ fileId, versionId }: { fileId: string; versionId: string }) =>
      fileApi.changeFileVersion({ fileId, versionId }),
    onSettled(_: any, __: any, { fileId }: { fileId: string }) {
      queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(fileId) });
      invalidateFolderSizes(queryCache);
    },
  });
});

export const restoreFileVersion = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ versionId }: { fileId: string; versionId: string }) =>
      fileApi.restoreVersion(versionId),
    onSettled(_: any, __: any, { fileId }: { fileId: string }) {
      queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(fileId) });
      queryCache.invalidateQueries({
        key: [...FILES_QUERY_KEYS.root, "versions-for-file", fileId],
      });
      invalidateFolderSizes(queryCache);
      // Restoring a version also takes its file out of the trash.
      invalidatePlaylistTracks(queryCache);
      invalidateTrash(queryCache);
    },
  });
});
