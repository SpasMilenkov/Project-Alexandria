import { type QueryCache, defineMutation, useMutation, useQueryCache } from "@pinia/colada";

import type { NotesSettings } from "@/api/settings";

import {
  type CreateNoteRequest,
  type FileContentSaveResult,
  type RenameNoteRequest,
  type SaveNoteContentRequest,
  type SaveNoteDraftRequest,
  notesApi,
} from "@/api/notes";
import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";
import { FILES_QUERY_KEYS } from "@/queries/files";
import { LINK_QUERY_KEYS } from "@/queries/links";
import { NOTES_QUERY_KEYS } from "@/queries/notes";
import { SETTINGS_QUERY_KEYS } from "@/queries/settings";

// A new version changes the file's size and dates in every list that shows it, and the subtree
// sizes of the folders above it. Searches can match the new text.
const invalidateAfterWrite = (queryCache: QueryCache, saved: FileContentSaveResult) => {
  queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(saved.fileId) });
  queryCache.invalidateQueries({
    key: [...FILES_QUERY_KEYS.root, "versions-for-file", saved.fileId],
  });
  queryCache.invalidateQueries({ key: [...FILES_QUERY_KEYS.root, "search-files"] });

  const listing = saved.directoryId
    ? [...FILES_QUERY_KEYS.root, "sub-files", saved.directoryId]
    : [...FILES_QUERY_KEYS.root, "root-sub-files"];

  queryCache.invalidateQueries({ key: listing });
  queryCache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root });

  // The server indexes a saved version's links before answering, so whatever it now mentions,
  // or stopped mentioning, is ready to show.
  queryCache.invalidateQueries({ key: LINK_QUERY_KEYS.backlinksRoot });
  queryCache.invalidateQueries({ key: NOTES_QUERY_KEYS.summariesRoot });
};

export const saveNoteContent = defineMutation(() => {
  const queryCache = useQueryCache();

  return useMutation({
    mutation: (request: SaveNoteContentRequest) => notesApi.saveContent(request),
    onSuccess(saved, request) {
      if (saved.unchanged) return;

      // The editor already holds this text, so reopening the version needs no request.
      queryCache.setQueryData(NOTES_QUERY_KEYS.versionText(saved.versionId), request.content);
      invalidateAfterWrite(queryCache, saved);
    },
  });
});

// A rename changes the name in every list that shows the file, and what name searches find.
export const renameNote = defineMutation(() => {
  const queryCache = useQueryCache();

  return useMutation({
    mutation: (request: RenameNoteRequest & { directoryId: string | null }) =>
      notesApi.rename(request),
    onSettled(_renamed, _error, request) {
      queryCache.invalidateQueries({ exact: true, key: FILES_QUERY_KEYS.getFile(request.fileId) });
      queryCache.invalidateQueries({ key: [...FILES_QUERY_KEYS.root, "search-files"] });

      const listing = request.directoryId
        ? [...FILES_QUERY_KEYS.root, "sub-files", request.directoryId]
        : [...FILES_QUERY_KEYS.root, "root-sub-files"];

      queryCache.invalidateQueries({ key: listing });
    },
  });
});

// A draft is not a version, so lists, sizes and searches stay as they were. Only the name can
// change, once per note, when the draft named one still called "Untitled"; every file query is
// refreshed then rather than working out which listings show it.
export const saveNoteDraft = defineMutation(() => {
  const queryCache = useQueryCache();

  return useMutation({
    mutation: (request: SaveNoteDraftRequest) => notesApi.saveDraft(request),
    onSuccess(saved) {
      if (saved.renamedTo) queryCache.invalidateQueries({ key: FILES_QUERY_KEYS.root });
    },
  });
});

export const discardNoteDraft = defineMutation(() =>
  useMutation({
    mutation: ({ fileId, revision }: { fileId: string; revision: string }) =>
      notesApi.discardDraft(fileId, revision),
  }),
);

// Asked once per upload rather than cached, so a folder trashed in another tab is never used.
// The stored choice only moves when the server adopted or created a folder, which is also the
// only time folder lists change.
export const ensureAttachmentsFolder = defineMutation(() => {
  const queryCache = useQueryCache();

  return useMutation({
    mutation: () => notesApi.ensureAttachmentsFolder(),
    onSuccess(folder) {
      const stored = queryCache.getQueryData<NotesSettings>(SETTINGS_QUERY_KEYS.notes());

      if (stored?.attachmentsFolderId === folder.id) return;

      queryCache.setQueryData(SETTINGS_QUERY_KEYS.notes(), { attachmentsFolderId: folder.id });
      queryCache.invalidateQueries({ key: NOTES_QUERY_KEYS.folder() });
      queryCache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root });
    },
  });
});

export const createNote = defineMutation(() => {
  const queryCache = useQueryCache();

  return useMutation({
    mutation: (request: CreateNoteRequest) => notesApi.createNote(request),
    onSuccess(created, request) {
      queryCache.setQueryData(
        NOTES_QUERY_KEYS.versionText(created.versionId),
        request.content ?? "",
      );
      // The first note also creates the Notes folder at the root.
      queryCache.invalidateQueries({ key: NOTES_QUERY_KEYS.folder() });
      invalidateAfterWrite(queryCache, created);
    },
  });
});
