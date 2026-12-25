import type { Ref } from "vue";

import type { MediaFileDto } from "@/api/streaming";

import type { QueueEntry } from "./types";

export const createQueue = (entries: Ref<QueueEntry[]>) => {
  const add = (files: MediaFileDto[], group: string | null, next: boolean) => {
    const added = files.map((file) => ({ file, group }));
    entries.value = next ? [...added, ...entries.value] : [...entries.value, ...added];
  };

  const takeHead = (): QueueEntry | null => {
    const head = entries.value[0] ?? null;
    if (head) entries.value = entries.value.slice(1);
    return head;
  };

  return {
    add,
    takeHead,
    removeAt: (index: number) => {
      entries.value = entries.value.filter((_, i) => i !== index);
    },
    dropThrough: (index: number) => {
      entries.value = entries.value.slice(index + 1);
    },
    clear: () => {
      entries.value = [];
    },
  };
};
