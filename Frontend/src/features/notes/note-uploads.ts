import { NameTakenAction } from "@/enums";
import { rememberLocalPreview } from "@/features/notes/local-previews";
import { hashFile } from "@/features/upload/hash-pool";
import {
  UploadItemError,
  finalizeUpload,
  runUploadWindow,
  sendUpload,
} from "@/features/upload/upload-batches";

const FALLBACK_CONTENT_TYPE = "application/octet-stream";

// Sending the bytes takes most of an upload's time, so hashing and saving get thin slices of it.
const HASH_SHARE = 10;
const SEND_SHARE = 85;

export type NoteUploadOutcome =
  | { file: File; fileId: string; ok: true }
  | { error: unknown; file: File; ok: false };

/** What "Upload to…" hands back: the files and the folder picked for them. */
export interface NoteUploadToChoice {
  // Null is Home, the root of the files.
  folderId: string | null;
  files: File[];
}

export interface NoteUploadOptions {
  /** Called with a file's overall progress, 0 to 100, from hashing to saving. */
  onProgress?: (file: File, percent: number) => void;
  signal: AbortSignal;
}

const cancelled = () => new DOMException("Cancelled", "AbortError");

const uploadOne = async (
  file: File,
  directoryId: string | null,
  report: (percent: number) => void,
  signal: AbortSignal,
): Promise<string> => {
  const contentType = file.type || FALLBACK_CONTENT_TYPE;

  const hash = await hashFile(
    file,
    crypto.randomUUID(),
    (percent) => report((percent * HASH_SHARE) / 100),
    signal,
  );

  const uploadId = await sendUpload({
    blob: file,
    contentType,
    onInitialized: () => report(HASH_SHARE),
    onProgress: (percent) => report(HASH_SHARE + (percent * SEND_SHARE) / 100),
    request: { contentLength: file.size, contentType, directoryId, hash },
    signal,
  });

  // Embeds refuse encrypted files, so a note's uploads are never encrypted. A clashing name gets
  // a number instead, since a pasted "image.png" replacing another note's picture would be a
  // surprise.
  const fileId = await finalizeUpload(
    {
      directoryId,
      fileName: file.name,
      ifNameTaken: NameTakenAction.KeepBoth,
      isEncrypted: false,
      uploadId,
    },
    file.size,
    signal,
  );

  if (!fileId) {
    throw new UploadItemError(
      "The file was saved to its folder but could not be added to the note",
    );
  }

  report(100);

  return fileId;
};

/**
 * Uploads files for a note into one folder (null for the root) as new files, never new versions
 * of files already there. Outcomes come back in the order the files were given; one failure
 * leaves the rest alone, and aborting the signal stops whatever hasn't finished.
 */
export const uploadNoteFiles = async (
  files: readonly File[],
  directoryId: string | null,
  { onProgress, signal }: NoteUploadOptions,
): Promise<NoteUploadOutcome[]> => {
  const outcomes: (NoteUploadOutcome | undefined)[] = files.map(() => undefined);
  const indices = files.map((_file, index) => index);

  const run = async (index: number) => {
    const file = files[index];

    try {
      const fileId = await uploadOne(
        file,
        directoryId,
        (percent) => onProgress?.(file, percent),
        signal,
      );

      rememberLocalPreview(fileId, file);
      outcomes[index] = { file, fileId, ok: true };
    } catch (error) {
      outcomes[index] = { error, file, ok: false };
    }
  };

  await runUploadWindow(
    indices,
    run,
    (index) => files[index].size,
    () => signal.aborted,
  );

  // Files the window never started because the signal was aborted.
  return files.map((file, index) => outcomes[index] ?? { error: cancelled(), file, ok: false });
};
