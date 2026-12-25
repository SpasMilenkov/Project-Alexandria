import { acceptHMRUpdate, defineStore } from "pinia";
import { ref } from "vue";

export const useFileStore = defineStore("file", () => {
  const modificationOriginDirId = ref<string | null>(null);
  const selectedFiles = ref<string[]>([]);
  // true → paste copies; false → paste moves (cut). Shared so a cut started
  // in one explorer still moves when pasted in another tab.
  const copyMode = ref(true);

  const resetSessionState = () => {
    modificationOriginDirId.value = null;
    selectedFiles.value = [];
    copyMode.value = true;
  };

  return {
    copyMode,
    modificationOriginDirId,
    resetSessionState,
    selectedFiles,
  };
});

if (import.meta.hot) {
  import.meta.hot.accept(acceptHMRUpdate(useFileStore, import.meta.hot));
}
