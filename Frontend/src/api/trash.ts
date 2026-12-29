import type { PaginatedResponse } from "@/api/directory";

import { api } from "./client";

export interface TrashPathPart {
  id: string;
  name: string;
  isInTrash: boolean;
}

export interface TrashItem {
  id: string;
  isDirectory: boolean;
  name: string;
  deletedAt: string;
  restorableUntil: string;
  /** For a folder, the files that were deleted together with it. */
  size: number;
  fileCount: number;
  directoryCount: number;
  /** The folders above the item, outermost first. Empty for an item from Home. */
  location: TrashPathPart[];
}

export interface TrashRequest {
  nameContains?: string;
  /** Whole UTC day, "yyyy-MM-dd". */
  deletedAfter?: string;
  page: number;
  pageSize: number;
}

export interface TrashContentsRequest {
  directoryId: string;
  page: number;
  pageSize: number;
}

export interface RestoreTrashRequest {
  directoryIds: string[];
  fileIds: string[];
}

export interface RestoredItem {
  id: string;
  isDirectory: boolean;
  /** Numbered, as in "Ideas (2).md", when the old name was taken. */
  name: string;
  /** The folders above the item, outermost first. Empty for an item in Home. */
  location: { id: string; name: string }[];
}

export const trashApi = {
  getContents: ({ directoryId, page, pageSize }: TrashContentsRequest) =>
    api.get<PaginatedResponse<TrashItem>>(`/trash/directories/${directoryId}/contents`, {
      params: { page, pageSize },
    }),

  getTrash: ({ nameContains, deletedAfter, page, pageSize }: TrashRequest) =>
    api.get<PaginatedResponse<TrashItem>>("/trash", {
      params: { deletedAfter, nameContains, page, pageSize },
    }),

  /** Answers with the chosen items that came back; the others are left out. */
  restore: ({ directoryIds, fileIds }: RestoreTrashRequest) =>
    api.post<RestoredItem[]>("/trash/restore", { directoryIds, fileIds }),
};
