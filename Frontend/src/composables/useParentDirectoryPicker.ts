import { useQueryCache } from "@pinia/colada";
import { ref } from "vue";

import type { DirectoryOption } from "@/types/directory-option";

import { useAppToast } from "@/composables/useAppToast";
import { searchDirectory } from "@/queries/directories";
import { logger } from "@/utils/logger";

export const useParentDirectoryPicker = (initialId?: string, initialName?: string) => {
  const queryCache = useQueryCache();
  const appToast = useAppToast("folders");
  const selectedDirectoryId = ref<string | null>(initialId ?? null);
  const parentDirectoryOptions = ref<DirectoryOption[]>(
    initialId && initialName ? [{ id: initialId, label: initialName }] : [],
  );
  const isLoadingParentDirs = ref(false);

  const searchParentDirectory = async (query: string) => {
    if (!query.trim()) return;

    isLoadingParentDirs.value = true;
    try {
      const { data } = await queryCache.refresh(
        queryCache.ensure(searchDirectory({ isDeleted: false, nameContains: query, pageSize: 20 })),
      );

      if (data) {
        const newOptions = data.items.map((d) => ({ id: d.id, label: d.name }));
        const selectedId = selectedDirectoryId.value;
        const kept = parentDirectoryOptions.value.find((o) => o.id === selectedId);
        parentDirectoryOptions.value = kept
          ? [kept, ...newOptions.filter((o) => o.id !== selectedId)]
          : newOptions;
      }
    } catch (error) {
      logger.error("Folder picker: search failed", error);
      appToast.error("Couldn't search folders", error);
    } finally {
      isLoadingParentDirs.value = false;
    }
  };
  return { searchParentDirectory, parentDirectoryOptions, isLoadingParentDirs };
};
