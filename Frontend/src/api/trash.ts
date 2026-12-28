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

export const trashApi = {
  getContents: ({ directoryId, page, pageSize }: TrashContentsRequest) =>
    api.get<PaginatedResponse<TrashItem>>(`/trash/directories/${directoryId}/contents`, {
      params: { page, pageSize },
    }),

  getTrash: ({ nameContains, deletedAfter, page, pageSize }: TrashRequest) =>
    api.get<PaginatedResponse<TrashItem>>("/trash", {
      params: { deletedAfter, nameContains, page, pageSize },
    }),
};
