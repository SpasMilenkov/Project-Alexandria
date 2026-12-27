import { type Ref, nextTick, shallowRef, watch } from "vue";

import type { FileResult } from "@/api/file";

interface ExplorerRevealOptions {
  currentDirId: Ref<string | null>;
  filesList: Ref<FileResult[]>;
  hasMoreFiles: () => boolean;
  isPageLoading: () => boolean;
  loadMoreFiles: () => void;
  select: (fileId: string) => void;
}

interface RevealTarget {
  fileId: string;
  directoryId: string | null;
  onFound?: (file: FileResult) => void;
}

/**
 * Brings the explorer to one file: pages through its folder until the file is listed, then
 * selects it and scrolls it into view. Only the latest target counts. It is dropped when the
 * folder runs out of pages, since the file may have moved in the meantime, and when the user
 * leaves the folder first.
 */
export const useExplorerReveal = ({
  currentDirId,
  filesList,
  hasMoreFiles,
  isPageLoading,
  loadMoreFiles,
  select,
}: ExplorerRevealOptions) => {
  const target = shallowRef<RevealTarget | null>(null);

  const cancelReveal = () => {
    target.value = null;
  };

  const scrollToFile = async (fileId: string) => {
    await nextTick();

    const element = document.querySelector<HTMLElement>(`[data-file-id="${CSS.escape(fileId)}"]`);

    element?.scrollIntoView({ block: "center" });
    element?.focus({ preventScroll: true });
  };

  const check = () => {
    if (!target.value) return;

    const { directoryId, fileId, onFound } = target.value;
    const files = filesList.value;

    // The tab may still be listing the folder it started in, or waiting on the first page.
    if (currentDirId.value !== directoryId || files.length === 0) return;

    const file = files.find((candidate) => candidate.fileId === fileId);

    if (file) {
      cancelReveal();
      select(fileId);
      onFound?.(file);
      void scrollToFile(fileId);
      return;
    }

    // Asking for another page now would skip the one on its way, which checks again on arrival.
    if (isPageLoading()) return;

    if (!hasMoreFiles()) {
      cancelReveal();
      return;
    }

    loadMoreFiles();
  };

  watch(filesList, check);

  watch(currentDirId, (next, previous) => {
    const directoryId = target.value?.directoryId;

    if (previous === directoryId && next !== directoryId) cancelReveal();
  });

  const revealFile = (next: RevealTarget) => {
    target.value = next;
    check();
  };

  return { cancelReveal, revealFile };
};
