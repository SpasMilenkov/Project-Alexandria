import { computed, ref } from "vue";

import type { TrashItem } from "@/api/trash";

export type TrashCheckState = "checked" | "mixed" | "unchecked";

// Sharing a folder isn't enough: something deleted earlier stays its own entry in the trash.
const wasDeletedWith = (item: TrashItem, folder: TrashItem) =>
  item.deletedAt === folder.deletedAt && item.location.some((part) => part.id === folder.id);

/**
 * What is ticked on the trash page. A ticked folder stands for everything that was deleted with
 * it, so those items count as ticked without being in the selection themselves.
 */
export const useTrashSelection = () => {
  const selected = ref(new Map<string, TrashItem>());

  const items = computed(() => [...selected.value.values()]);

  const isIncluded = (item: TrashItem): boolean =>
    items.value.some((other) => other.id !== item.id && wasDeletedWith(item, other));

  const stateOf = (item: TrashItem): TrashCheckState => {
    if (selected.value.has(item.id) || isIncluded(item)) return "checked";
    if (item.isDirectory && items.value.some((other) => wasDeletedWith(other, item)))
      return "mixed";

    return "unchecked";
  };

  const select = (item: TrashItem) => {
    if (isIncluded(item)) return;

    for (const other of items.value) {
      if (wasDeletedWith(other, item)) selected.value.delete(other.id);
    }

    selected.value.set(item.id, item);
  };

  const toggle = (item: TrashItem) => {
    if (selected.value.has(item.id)) {
      selected.value.delete(item.id);
      return;
    }

    select(item);
  };

  const clear = () => {
    selected.value.clear();
  };

  // What comes back in total, folder contents included.
  const totals = computed(() => {
    const sum = { directories: 0, files: 0, size: 0 };

    for (const item of items.value) {
      sum.size += item.size;
      sum.files += item.isDirectory ? item.fileCount : 1;
      sum.directories += item.isDirectory ? item.directoryCount + 1 : 0;
    }

    return sum;
  });

  return { clear, isIncluded, items, select, stateOf, toggle, totals };
};

export type TrashSelection = ReturnType<typeof useTrashSelection>;
