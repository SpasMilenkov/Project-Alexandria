import type { TrashItem, TrashPathPart } from "@/api/trash";

import { formatCount } from "@/utils/count";

const DAY_MS = 86_400_000;
const EXPIRING_DAYS = 3;

export const HOME_LABEL = "Home";

/** "24 files, 2 folders": what comes back along with a folder. */
export const contentsLabel = (item: TrashItem): string => {
  const parts: string[] = [];

  if (item.fileCount > 0) parts.push(formatCount(item.fileCount, "file"));
  if (item.directoryCount > 0) parts.push(formatCount(item.directoryCount, "folder"));
  if (parts.length === 0) return "Empty folder";

  return parts.join(", ");
};

export const daysLeft = (item: TrashItem, now = Date.now()): number =>
  Math.max(0, Math.ceil((new Date(item.restorableUntil).getTime() - now) / DAY_MS));

export const isExpiring = (item: TrashItem, now = Date.now()): boolean =>
  daysLeft(item, now) <= EXPIRING_DAYS;

/** "Home / Music / ATLUS", for sentences and tooltips. */
export const locationLabel = (location: { name: string }[]): string =>
  [HOME_LABEL, ...location.map((part) => part.name)].join(" / ");

/** The same, naming the folders that are deleted as well. */
export const locationTitle = (location: TrashPathPart[]): string =>
  [
    HOME_LABEL,
    ...location.map((part) => (part.isInTrash ? `${part.name} (in the trash)` : part.name)),
  ].join(" / ");

/**
 * The end of a path says the most about where something was, so a long one loses its middle. A
 * folder that is deleted too always stays visible.
 */
export const shortLocation = (location: TrashPathPart[]): (TrashPathPart | null)[] => {
  if (location.length <= 2) return location;

  const parts: (TrashPathPart | null)[] = [];

  location.forEach((part, index) => {
    if (index === location.length - 1 || part.isInTrash) {
      parts.push(part);
      return;
    }

    if (parts.at(-1) !== null) parts.push(null);
  });

  return parts;
};
