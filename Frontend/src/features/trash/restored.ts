import type { TrashItem } from "@/api/trash";

import { describeExplorerItems, quoted } from "@/features/toast/format";
import { locationLabel } from "@/features/trash/presentation";

export const describeTrashItems = (items: TrashItem[]): string => {
  const [first] = items;
  if (first && items.length === 1) return quoted(first.name);

  const folders = items.filter((item) => item.isDirectory).length;

  return describeExplorerItems(items.length - folders, folders);
};

/**
 * The deleted folder that still hides an item after restoring, or null when the item can be
 * reached again. A folder restored in the same go opens the way to everything below it.
 */
export const hidingFolder = (item: TrashItem, restored: TrashItem[]): string | null => {
  const restoredIds = new Set(restored.map((other) => other.id));

  for (const part of item.location) {
    if (restoredIds.has(part.id)) return null;
    if (part.isInTrash) return part.name;
  }

  return null;
};

export const describeWhereRestored = (restored: TrashItem[]): string => {
  const hidden = restored.filter((item) => hidingFolder(item, restored) !== null);
  const [first] = restored;

  if (first && restored.length === 1) {
    const folder = hidingFolder(first, restored);
    if (folder) return `It's inside ${quoted(folder)}, which is still in the trash.`;

    return `It's back in ${locationLabel(first.location)}.`;
  }

  if (hidden.length > 0) return "Some of it is inside folders that are still in the trash.";

  return "Everything is back where it was.";
};

export interface FolderToOpen {
  /** Null is Home. */
  directoryId: string | null;
}

const parentIdOf = (item: TrashItem): string | null => item.location.at(-1)?.id ?? null;

/**
 * Where to look for what came back: a restored folder itself, or the folder the items share.
 * Null when they went to different places or are still hidden by a deleted folder.
 */
export const folderToOpen = (restored: TrashItem[]): FolderToOpen | null => {
  const [first] = restored;
  if (!first || restored.some((item) => hidingFolder(item, restored) !== null)) return null;

  if (restored.length === 1 && first.isDirectory) return { directoryId: first.id };

  const parentId = parentIdOf(first);
  if (restored.some((item) => parentIdOf(item) !== parentId)) return null;

  return { directoryId: parentId };
};

/** Whether restoring one of the folders reaches the item too. */
export const isInsideAny = (item: TrashItem, folders: TrashItem[]): boolean =>
  item.location.some((part) => folders.some((folder) => folder.id === part.id));
