import type { RestoredItem, TrashItem } from "@/api/trash";

import { describeExplorerItems, quoted } from "@/features/toast/format";
import { locationLabel } from "@/features/trash/presentation";

export const NOTHING_RESTORED = "Already restored, or deleted more than 30 days ago.";

/** An item as it was in the trash, next to what came back. */
export interface RestoredPair {
  before: TrashItem;
  after: RestoredItem;
}

export const describeTrashItems = (items: TrashItem[]): string => {
  const [first] = items;
  if (first && items.length === 1) return quoted(first.name);

  const folders = items.filter((item) => item.isDirectory).length;

  return describeExplorerItems(items.length - folders, folders);
};

export const splitRestored = (chosen: TrashItem[], restored: RestoredItem[]) => {
  const byId = new Map(restored.map((item) => [item.id, item]));
  const pairs: RestoredPair[] = [];
  const missing: TrashItem[] = [];

  for (const before of chosen) {
    const after = byId.get(before.id);

    if (after) pairs.push({ after, before });
    else missing.push(before);
  }

  return { missing, pairs };
};

const wasRenamed = ({ before, after }: RestoredPair) => before.name !== after.name;

/**
 * Whether a folder above the item was in the trash and came back only to hold it. A folder that
 * was chosen as well brings its own contents, so there is nothing to explain.
 */
const revivedFolder = ({ before }: RestoredPair, pairs: RestoredPair[]): boolean => {
  const chosenIds = new Set(pairs.map((pair) => pair.before.id));

  for (const part of before.location) {
    if (chosenIds.has(part.id)) return false;
    if (part.isInTrash) return true;
  }

  return false;
};

/** Names the item, and its new name too when the old one was taken. */
export const restoredOneTitle = (oldName: string, newName: string): string => {
  if (oldName === newName) return `Restored ${quoted(newName)}`;

  return `Restored ${quoted(oldName)} as ${quoted(newName)}`;
};

export const restoredTitle = (pairs: RestoredPair[]): string => {
  const [first] = pairs;

  if (first && pairs.length === 1) return restoredOneTitle(first.before.name, first.after.name);

  return `Restored ${describeTrashItems(pairs.map((pair) => pair.before))}`;
};

export const describeRenamed = (count: number): string => {
  if (count === 1) return "1 item was renamed because its name is already in use.";

  return `${count} items were renamed because their names are already in use.`;
};

const describeOne = (pair: RestoredPair): string => {
  const place = `Moved back to ${locationLabel(pair.after.location)}.`;
  const sentences = wasRenamed(pair) ? ["The original name is already in use.", place] : [place];

  if (revivedFolder(pair, [pair]))
    sentences.push("Its folder was also restored, without its other contents.");

  return sentences.join(" ");
};

export const describeWhereRestored = (pairs: RestoredPair[]): string => {
  const [first] = pairs;
  if (first && pairs.length === 1) return describeOne(first);

  const sentences = ["Moved back to their original folders."];
  const renamed = pairs.filter(wasRenamed).length;

  if (renamed > 0) sentences.push(describeRenamed(renamed));

  if (pairs.some((pair) => revivedFolder(pair, pairs)))
    sentences.push("Their deleted folders were also restored, without the other contents.");

  return sentences.join(" ");
};

export interface FolderToOpen {
  /** Null is Home. */
  directoryId: string | null;
}

const parentIdOf = ({ after }: RestoredPair): string | null => after.location.at(-1)?.id ?? null;

/**
 * Where to look for what came back: a restored folder itself, or the folder the items share.
 * Null when they went to different places.
 */
export const folderToOpen = (pairs: RestoredPair[]): FolderToOpen | null => {
  const [first] = pairs;
  if (!first) return null;

  if (pairs.length === 1 && first.after.isDirectory) return { directoryId: first.after.id };

  const parentId = parentIdOf(first);
  if (pairs.some((pair) => parentIdOf(pair) !== parentId)) return null;

  return { directoryId: parentId };
};
