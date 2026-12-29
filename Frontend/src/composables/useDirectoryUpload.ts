import type { TreeItem } from "@nuxt/ui";

import { computed, ref } from "vue";

import { UploadSkipReason } from "@/enums";
import { hashFile } from "@/features/upload/hash-pool";
import {
  finalizeUpload,
  runUploadWindow,
  sendUploadIfNeeded,
} from "@/features/upload/upload-batches";
import { formatBytes } from "@/utils/size";

// types

export type UploadStatus = "pending" | "hashing" | "uploading" | "success" | "error";
export type FolderStatus = "pending" | "uploading" | "complete" | "error";

export interface FileUploadStatus {
  file: File;
  relativePath: string;
  status: UploadStatus;
  progress: number;
  error?: string;
  directoryId?: string;
  /** Set when it finished without being sent, because of the file its folder already has. */
  skipped?: UploadSkipReason;
  abortController: AbortController;
}

export interface FileEntry {
  file: File;
  relativePath: string;
}

export interface DirectoryTreeItem extends TreeItem {
  fullPath: string;
  isFolder: boolean;
  relativePath?: string;
  fileSize?: number;
  children?: DirectoryTreeItem[];
}

// constants

export const VIRTUALIZE_THRESHOLD = 150;

// Declared type for files whose type the browser cannot determine. The server resolves the
// real type from the file content, so this is only a hint.
export const FALLBACK_CONTENT_TYPE = "application/octet-stream";

// composable

// oxlint-disable-next-line max-lines-per-function, oxlint-disable-next-line max-statements
export const useDirectoryUpload = () => {
  const fileStatuses = ref<FileUploadStatus[]>([]);
  const uploading = ref(false);
  const cancelled = ref(false);

  // computed — stats

  const totalFiles = computed(() => fileStatuses.value.length);

  const completedFiles = computed(
    () => fileStatuses.value.filter((f) => f.status === "success" || f.status === "error").length,
  );

  const successfulFiles = computed(
    () => fileStatuses.value.filter((f) => f.status === "success").length,
  );

  const countSkipped = (reason: UploadSkipReason) =>
    fileStatuses.value.filter((f) => f.skipped === reason).length;

  const unchangedFiles = computed(() => countSkipped(UploadSkipReason.Unchanged));

  const encryptedFiles = computed(() => countSkipped(UploadSkipReason.Encrypted));

  const uploadedFiles = computed(
    () => successfulFiles.value - unchangedFiles.value - encryptedFiles.value,
  );

  const failedFiles = computed(() => fileStatuses.value.filter((f) => f.status === "error"));

  const activeFiles = computed(
    () =>
      fileStatuses.value.filter((f) => f.status === "hashing" || f.status === "uploading").length,
  );

  const overallProgress = computed(() => {
    if (totalFiles.value === 0) return 0;
    const sum = fileStatuses.value.reduce((acc, f) => {
      if (f.status === "success") return acc + 100;
      if (f.status === "hashing" || f.status === "uploading") return acc + f.progress;
      return acc;
    }, 0);
    return Math.round(sum / totalFiles.value);
  });

  const summaryBarColor = computed(() => {
    if (uploading.value) return "primary" as const;
    if (
      failedFiles.value.length > 0 &&
      successfulFiles.value === totalFiles.value - failedFiles.value.length
    )
      return "warning" as const;
    if (failedFiles.value.length > 0) return "error" as const;
    return "success" as const;
  });

  const shouldVirtualize = computed(() => fileStatuses.value.length > VIRTUALIZE_THRESHOLD);

  // O(1) status lookup

  const statusMap = computed(() => new Map(fileStatuses.value.map((s) => [s.relativePath, s])));

  // folder status aggregation

  const folderStatusMap = computed((): Map<string, FolderStatus> => {
    const map = new Map<string, FolderStatus>();
    if (fileStatuses.value.length === 0) return map;

    const folderPaths = new Set<string>();
    for (const { relativePath } of fileStatuses.value) {
      const parts = relativePath.split("/");
      for (let i = 1; i < parts.length; i++) {
        folderPaths.add(parts.slice(0, i).join("/"));
      }
    }

    for (const folderPath of folderPaths) {
      const children = fileStatuses.value.filter((s) =>
        s.relativePath.startsWith(`${folderPath}/`),
      );
      const hasActive = children.some((c) => c.status === "hashing" || c.status === "uploading");
      const hasError = children.some((c) => c.status === "error");
      const allDone = children.every((c) => c.status === "success");

      let status: FolderStatus = "pending";
      if (hasActive) status = "uploading";
      else if (allDone) status = "complete";
      else if (hasError) status = "error";

      map.set(folderPath, status);
    }

    return map;
  });

  const folderChildCountMap = computed((): Map<string, { total: number; done: number }> => {
    const map = new Map<string, { total: number; done: number }>();
    if (fileStatuses.value.length === 0) return map;

    const folderPaths = new Set<string>();
    for (const { relativePath } of fileStatuses.value) {
      const parts = relativePath.split("/");
      for (let i = 1; i < parts.length; i++) {
        folderPaths.add(parts.slice(0, i).join("/"));
      }
    }

    for (const folderPath of folderPaths) {
      const children = fileStatuses.value.filter((s) =>
        s.relativePath.startsWith(`${folderPath}/`),
      );
      map.set(folderPath, {
        done: children.filter((c) => c.status === "success").length,
        total: children.length,
      });
    }

    return map;
  });

  // tree building

  const buildFileTree = (entries: FileEntry[]): DirectoryTreeItem[] => {
    const root = [] as DirectoryTreeItem[];
    const folderMap = new Map<string, DirectoryTreeItem>();

    const getOrCreateFolder = (
      parts: string[],
      depth: number,
      parent: DirectoryTreeItem[],
    ): DirectoryTreeItem[] => {
      if (depth >= parts.length - 1) return parent;
      const segmentPath = parts.slice(0, depth + 1).join("/");

      if (!folderMap.has(segmentPath)) {
        const node: DirectoryTreeItem = {
          children: [],
          defaultExpanded: depth < 2,
          fullPath: segmentPath,
          isFolder: true,
          label: parts[depth],
        };
        parent.push(node);
        folderMap.set(segmentPath, node);
      }

      return getOrCreateFolder(parts, depth + 1, folderMap.get(segmentPath)!.children!);
    };

    for (const entry of entries) {
      const parts = entry.relativePath.split("/");
      if (parts.length === 1) {
        root.push({
          fileSize: entry.file.size,
          fullPath: entry.relativePath,
          isFolder: false,
          label: entry.file.name,
          relativePath: entry.relativePath,
        });
      } else {
        const parentList = getOrCreateFolder(parts, 0, root);
        parentList.push({
          fileSize: entry.file.size,
          fullPath: entry.relativePath,
          isFolder: false,
          label: parts[parts.length - 1],
          relativePath: entry.relativePath,
        });
      }
    }

    return root;
  };

  // treeItems — uses fileStatuses when upload has started, raw entries before

  const buildTreeFromStatuses = (): DirectoryTreeItem[] =>
    buildFileTree(fileStatuses.value.map((s) => ({ file: s.file, relativePath: s.relativePath })));

  // per-file upload pipeline

  const uploadSingleFile = async (fileStatus: FileUploadStatus): Promise<boolean> => {
    const { signal } = fileStatus.abortController;

    // guard for files that were pending when cancelAll() fired
    if (signal.aborted) {
      fileStatus.status = "error";
      fileStatus.error = "Cancelled";
      return false;
    }

    try {
      const { file } = fileStatus;
      // Single source of truth: the presigned PUT is signed with the type sent to initialize,
      // so both calls must use exactly this value.
      const contentType = file.type || FALLBACK_CONTENT_TYPE;

      fileStatus.status = "hashing";
      fileStatus.progress = 0;

      const hash = await hashFile(
        file,
        fileStatus.relativePath,
        (pct) => {
          fileStatus.progress = Math.round(pct * 0.25);
        },
        signal,
      );

      fileStatus.progress = 25;
      const sent = await sendUploadIfNeeded(
        {
          blob: file,
          contentType,
          onInitialized: () => {
            fileStatus.progress = 30;
            fileStatus.status = "uploading";
          },
          onProgress: (pct) => {
            fileStatus.progress = 30 + Math.round(pct * 0.65);
          },
          request: {
            contentLength: file.size,
            contentType,
            directoryId: fileStatus.directoryId,
            hash,
          },
          signal,
        },
        file.name,
      );

      if (typeof sent === "string") {
        fileStatus.progress = 95;
        await finalizeUpload(
          {
            directoryId: fileStatus.directoryId || undefined,
            fileName: file.name,
            uploadId: sent,
            isEncrypted: false,
          },
          file.size,
          signal,
        );
      } else {
        fileStatus.skipped = sent;
      }

      fileStatus.status = "success";
      fileStatus.progress = 100;
      return true;
    } catch (err: any) {
      const isCancelled = err instanceof DOMException && err.name === "AbortError";
      fileStatus.status = "error";
      fileStatus.error = isCancelled
        ? "Cancelled"
        : (err.data?.message ?? err.data?.error ?? err.message ?? "Unknown error");
      return false;
    }
  };

  const runFiles = (files: FileUploadStatus[]) =>
    runUploadWindow(
      files,
      uploadSingleFile,
      (fs) => fs.file.size,
      () => cancelled.value,
    );

  // main pipeline entry point — called by both modals

  const startUploadPipeline = async (
    entries: FileEntry[],
    directoryMapping: Record<string, string | null>,
  ) => {
    fileStatuses.value = entries.map(({ file, relativePath }) => ({
      abortController: new AbortController(),
      directoryId: directoryMapping[relativePath] || undefined,
      error: undefined,
      file,
      progress: 0,
      relativePath,
      status: "pending" as UploadStatus,
    }));

    await runFiles(fileStatuses.value);
  };

  const cancelAll = () => {
    cancelled.value = true;
    // abort every controller — pending files will hit the signal.aborted guard,
    // in-flight files will be interrupted mid-upload
    fileStatuses.value.forEach((fs) => {
      if (fs.status !== "success") fs.abortController.abort();
    });
  };

  const retryFailedUploads = async () => {
    const failed = fileStatuses.value.filter((f) => f.status === "error");
    if (failed.length === 0) return;

    // clear cancelled flag so the shouldStop guard doesn't immediately skip everything
    cancelled.value = false;

    failed.forEach((f) => {
      f.status = "pending";
      f.progress = 0;
      f.error = undefined;
      f.abortController = new AbortController();
    });

    await runFiles(failed);
  };

  const reset = () => {
    fileStatuses.value = [];
    uploading.value = false;
    cancelled.value = false;
  };

  // slot helpers — shared between both modals

  const statusIcon = (status: UploadStatus) => {
    switch (status) {
      case "pending":
        return "i-lucide-circle";
      case "hashing":
        return "i-lucide-loader-circle";
      case "uploading":
        return "i-lucide-loader-circle";
      case "success":
        return "i-lucide-circle-check";
      case "error":
        return "i-lucide-circle-x";
    }
  };

  const statusIconClass = (status: UploadStatus) => {
    switch (status) {
      case "pending":
        return "text-gray-400 dark:text-gray-600";
      case "hashing":
        return "text-primary";
      case "uploading":
        return "text-primary";
      case "success":
        return "text-success";
      case "error":
        return "text-error";
    }
  };

  const folderIconClass = (folderPath: string) => {
    const status = folderStatusMap.value.get(folderPath);
    switch (status) {
      case "uploading":
        return "text-primary";
      case "complete":
        return "text-success";
      case "error":
        return "text-error";
      default:
        return "text-gray-500 dark:text-gray-500";
    }
  };

  // oxlint-disable-next-line sort-keys
  return {
    // state
    fileStatuses,
    uploading,
    cancelled,
    // computed
    totalFiles,
    completedFiles,
    successfulFiles,
    unchangedFiles,
    encryptedFiles,
    uploadedFiles,
    failedFiles,
    activeFiles,
    overallProgress,
    summaryBarColor,
    shouldVirtualize,
    statusMap,
    folderStatusMap,
    folderChildCountMap,
    // methods
    buildFileTree,
    buildTreeFromStatuses,
    uploadSingleFile,
    startUploadPipeline,
    cancelAll,
    retryFailedUploads,
    reset,
    // slot helpers
    statusIcon,
    statusIconClass,
    folderIconClass,
    // formatBytes re-exported for convenience in templates
    formatBytes,
  };
};
