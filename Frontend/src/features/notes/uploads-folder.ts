import type { NotesFolderPart } from "@/features/notes/notes-page";

export const DEFAULT_UPLOADS_FOLDER_LABEL = "Notes / Attachments";

// The server names the folder it makes "Attachments", counting up ("Attachments 2") when a
// trashed folder still holds the name.
const DEFAULT_NAME = /^Attachments(?: \d+)?$/u;

/**
 * Whether the uploads folder the settings name is the one the server made on the first upload,
 * which it records as soon as it exists. Only a folder picked by hand counts as a change.
 */
export const isDefaultUploadsFolder = (
  folderId: string | null,
  path: readonly NotesFolderPart[],
  notesFolderId: string | undefined,
): boolean => {
  if (folderId === null) return true;

  const folder = path.at(-1);
  const parent = path.at(-2);

  if (!folder || !parent || folder.id !== folderId) return false;

  return parent.id === notesFolderId && DEFAULT_NAME.test(folder.name);
};
