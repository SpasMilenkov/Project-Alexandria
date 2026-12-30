import type { GalleryPhoto } from "@/api/gallery";
import type { RestoredItem } from "@/api/trash";

import { photosSubject } from "@/features/gallery/selection";
import { describeRenamed } from "@/features/toast/format";
import { restoredOneTitle } from "@/features/trash/restored";

interface UndoneTrash {
  /** Null when no photo came back. */
  success: { title: string; description?: string } | null;
  missing: GalleryPhoto[];
}

/** What to say after an undo, going by what the server really brought back. */
export const describeUndo = (photos: GalleryPhoto[], restored: RestoredItem[]): UndoneTrash => {
  const newNames = new Map(restored.map(({ id, name }) => [id, name]));
  const back = photos.filter(({ fileId }) => newNames.has(fileId));
  const missing = photos.filter(({ fileId }) => !newNames.has(fileId));

  const [first] = back;
  if (!first) return { missing, success: null };

  if (back.length === 1) {
    const newName = newNames.get(first.fileId) ?? first.name;

    return { missing, success: { title: restoredOneTitle(first.name, newName) } };
  }

  const renamed = back.filter(({ fileId, name }) => newNames.get(fileId) !== name).length;

  return {
    missing,
    success: {
      description: renamed > 0 ? describeRenamed(renamed) : undefined,
      title: `Restored ${photosSubject(back)}`,
    },
  };
};
