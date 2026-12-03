import { useQuery } from "@pinia/colada";
import { computed } from "vue";

import {
  DEFAULT_UPLOADS_FOLDER_LABEL,
  isDefaultUploadsFolder,
} from "@/features/notes/uploads-folder";
import { directoryPath } from "@/queries/directories";
import { getNotesFolder } from "@/queries/notes";
import { notesSettings } from "@/queries/settings";

/** The folder note uploads go to, as the settings name it, and whether it is the default one. */
export const useNotesUploadsFolder = () => {
  const { data: settings, isPending } = useQuery(notesSettings);
  const { data: notesFolder } = useQuery(getNotesFolder);

  const folderId = computed(() => settings.value?.attachmentsFolderId ?? null);

  const { data: path } = useQuery(() => directoryPath(folderId.value ?? ""));

  const pathParts = computed(() => {
    if (folderId.value === null) return [];

    return path.value?.pathParts ?? [];
  });

  // A folder whose path can't be read counts as the default until it can: the "changed" dot
  // would otherwise flash while it loads, and a folder that is gone is replaced by the default
  // on the next upload anyway.
  const isDefault = computed(() => {
    if (pathParts.value.length === 0) return true;

    return isDefaultUploadsFolder(folderId.value, pathParts.value, notesFolder.value?.id);
  });

  const label = computed(() => {
    if (folderId.value === null) return DEFAULT_UPLOADS_FOLDER_LABEL;

    const names = pathParts.value.map((part) => part.name);

    if (names.length === 0) return "Selected folder";

    return names.join(" / ");
  });

  return { folderId, isDefault, isPending, label };
};
