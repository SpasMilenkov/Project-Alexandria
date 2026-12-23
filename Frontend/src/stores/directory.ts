import { acceptHMRUpdate, defineStore } from "pinia";
import { ref } from "vue";

import { type SearchDirectoryRequest, directoryApi } from "@/api/directory";
import { isApiError } from "@/api/errors";

export const useDirectoryStore = defineStore(
  "directory",
  () => {
    // State
    const selectedDirectories = ref<string[]>([]);
    const modificationOriginDirId = ref<string | null>(null);
    const error = ref<string | null>(null);

    const searchDirectory = async (req: SearchDirectoryRequest) => {
      error.value = null;
      try {
        const response = await directoryApi.searchDirectory(req);

        return { data: response, success: true };
      } catch (err: unknown) {
        const message = handleError(err, "Failed to find directory");
        return { error: message, success: false };
      }
    };

    // Helper functions
    const handleError = (err: unknown, defaultMessage: string): string => {
      let message = defaultMessage;
      if (err instanceof Error) {
        ({ message } = err);
      }
      if (isApiError(err) && err.data) {
        message = (err.data as { message?: string }).message ?? message;
      }
      error.value = message;
      return message;
    };

    const resetSessionState = () => {
      selectedDirectories.value = [];
      modificationOriginDirId.value = null;
      error.value = null;
    };

    // oxlint-disable-next-line sort-keys
    return {
      // State
      selectedDirectories,
      modificationOriginDirId,
      error,
      // Actions
      searchDirectory,
      resetSessionState,
    };
  },
  { persist: true },
);

if (import.meta.hot) {
  import.meta.hot.accept(acceptHMRUpdate(useDirectoryStore, import.meta.hot));
}
