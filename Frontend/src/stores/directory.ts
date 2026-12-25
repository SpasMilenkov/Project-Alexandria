import { acceptHMRUpdate, defineStore } from "pinia";
import { ref } from "vue";

export const useDirectoryStore = defineStore(
  "directory",
  () => {
    const selectedDirectories = ref<string[]>([]);
    const modificationOriginDirId = ref<string | null>(null);

    const resetSessionState = () => {
      selectedDirectories.value = [];
      modificationOriginDirId.value = null;
    };

    return {
      modificationOriginDirId,
      resetSessionState,
      selectedDirectories,
    };
  },
  { persist: true },
);

if (import.meta.hot) {
  import.meta.hot.accept(acceptHMRUpdate(useDirectoryStore, import.meta.hot));
}
