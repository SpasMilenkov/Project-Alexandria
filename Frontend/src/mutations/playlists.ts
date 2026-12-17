import { defineMutation, useMutation, useQueryCache } from "@pinia/colada";

import {
  type AddPlaylistItemRequest,
  type AddPlaylistSongsRequest,
  type CreatePlaylistRequest,
  type CreatedPlaylistResponse,
  type ReorderPlaylistItemsRequest,
  type UpdatePlaylistRequest,
  playlistApi,
} from "@/api/playlist";
import { PLAYLIST_QUERY_KEYS } from "@/queries/playlist";
import { usePlayerStore } from "@/stores/stream-player";

export interface CreatePlaylistVars {
  req: Omit<CreatePlaylistRequest, "ambientTheme" | "hasCover">;
  coverFile?: File;
  ambientTheme?: string;
}

export interface CreatedPlaylist extends CreatedPlaylistResponse {
  // Set when the playlist was created but its cover didn't upload.
  coverError: unknown;
}

const createWithCover = async ({
  req,
  coverFile,
  ambientTheme,
}: CreatePlaylistVars): Promise<CreatedPlaylist> => {
  const created = await playlistApi.create({ ...req, hasCover: Boolean(coverFile) });

  if (!coverFile) return { ...created, coverError: null };

  const { id } = created.playlist;

  // The playlist already exists at this point, so a cover failure must not read as a failed create.
  try {
    await playlistApi.uploadPlaylistCover(id, coverFile);

    if (ambientTheme) await playlistApi.update(id, { ambientTheme });
  } catch (err) {
    return { ...created, coverError: err };
  }

  return { ...created, coverError: null };
};

export const createPlaylist = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    // Lists refresh only after the upload: a cover requested too early is a 404 that nginx caches.
    mutation: createWithCover,
    onSettled() {
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.root });
    },
  });
});

export const updatePlaylist = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ id, req }: { id: string; req: UpdatePlaylistRequest }) =>
      playlistApi.update(id, req),
    onSettled(_data, _error, vars) {
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.detail(vars.id) });
      // name, cover, and itemCount visible in list cards can change
      queryCache.invalidateQueries({ key: [...PLAYLIST_QUERY_KEYS.root, "list"] });
    },
  });
});

export const deletePlaylist = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: (id: string) => playlistApi.delete(id),
    onSuccess(_data, id) {
      usePlayerStore().contextSourceChanged(id, { deleted: true });
    },
    onSettled() {
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.root });
    },
  });
});

export const setPlaylistFavorite = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ playlistId, isStarred }: { playlistId: string; isStarred: boolean }) =>
      playlistApi.setFavorite(playlistId, isStarred),
    onSettled() {
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.root });
    },
  });
});

export const addPlaylistItem = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ playlistId, req }: { playlistId: string; req: AddPlaylistItemRequest }) =>
      playlistApi.addItem(playlistId, req),
    onSuccess(_data, vars) {
      usePlayerStore().contextSourceChanged(vars.playlistId, {});
    },
    onSettled(_data, _error, vars) {
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.detail(vars.playlistId) });
      // itemCount on the list card changes
      queryCache.invalidateQueries({ key: [...PLAYLIST_QUERY_KEYS.root, "list"] });
    },
  });
});

export const addPlaylistSongs = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ playlistId, req }: { playlistId: string; req: AddPlaylistSongsRequest }) =>
      playlistApi.addSongs(playlistId, req),
    onSuccess(_data, vars) {
      usePlayerStore().contextSourceChanged(vars.playlistId, {});
    },
    onSettled(_data, _error, vars) {
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.detail(vars.playlistId) });
      // itemCount on the list card changes
      queryCache.invalidateQueries({ key: [...PLAYLIST_QUERY_KEYS.root, "list"] });
    },
  });
});

export const removePlaylistItem = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ playlistId, itemId }: { playlistId: string; itemId: string }) =>
      playlistApi.removeItem(playlistId, itemId),
    onSuccess(_data, vars) {
      usePlayerStore().contextSourceChanged(vars.playlistId, { removedItemId: vars.itemId });
    },
    onSettled(_data, _error, vars) {
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.detail(vars.playlistId) });
      queryCache.invalidateQueries({ key: [...PLAYLIST_QUERY_KEYS.root, "list"] });
    },
  });
});

export const reorderPlaylistItems = defineMutation(() => {
  const queryCache = useQueryCache();
  return useMutation({
    mutation: ({ playlistId, req }: { playlistId: string; req: ReorderPlaylistItemsRequest }) =>
      playlistApi.reorderItems(playlistId, req),
    onSuccess(_data, vars) {
      usePlayerStore().contextSourceChanged(vars.playlistId, {});
    },
    onSettled(_data, _error, vars) {
      // only the detail carries ordered items, list cards are unaffected
      queryCache.invalidateQueries({ key: PLAYLIST_QUERY_KEYS.detail(vars.playlistId) });
    },
  });
});
