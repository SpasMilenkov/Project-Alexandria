import { api } from "./client";

export interface SetFavoritesRequest {
  directoryIds: string[];
  fileIds: string[];
  isStarred: boolean;
}

export const favoritesApi = {
  // All or nothing: one missing item refuses the whole selection.
  setFavorites: async (request: SetFavoritesRequest): Promise<void> => {
    await api.patch("/favorites/bulk", request);
  },
};
