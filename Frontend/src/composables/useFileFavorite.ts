import type { FileFavoriteResponse, FileResult } from "@/api/file";

import { useAppToast } from "@/composables/useAppToast";
import { quoted } from "@/features/toast/format";
import { setFileFavorite } from "@/mutations/files";

type FavoriteTarget = Pick<FileResult, "fileId" | "fileName" | "isStarred">;

/** Adds a file to the favorites or takes it out, and reports the outcome as a toast. */
export const useFileFavorite = () => {
  const filesToast = useAppToast("files");
  const { mutateAsync, isLoading: isFavoritePending } = setFileFavorite();

  // Resolves to the saved state, or null when nothing was saved.
  const toggleFavorite = async (file: FavoriteTarget): Promise<FileFavoriteResponse | null> => {
    if (isFavoritePending.value) return null;

    const name = quoted(file.fileName);

    try {
      const saved = await mutateAsync({ fileId: file.fileId, isStarred: !file.isStarred });

      filesToast.success(
        saved.isStarred ? `Added ${name} to favorites` : `Removed ${name} from favorites`,
      );

      return saved;
    } catch (error) {
      filesToast.error(`Couldn't update favorites for ${name}`, error);

      return null;
    }
  };

  return { isFavoritePending, toggleFavorite };
};
