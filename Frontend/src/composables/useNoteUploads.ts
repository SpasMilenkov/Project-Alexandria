import type { Editor } from "@tiptap/core";

import { useQueryCache } from "@pinia/colada";
import { type Ref, computed, onScopeDispose, shallowReactive } from "vue";

import type { UploadOutcome } from "@/features/site-icon/state";

import { useAppToast } from "@/composables/useAppToast";
import { useReportUploadActivity } from "@/composables/useReportUploadActivity";
import { LinkTargetKind } from "@/enums/link-target-kind";
import { noteEmbedContent } from "@/features/notes/embed-node";
import { renderNoteEmbedMarkdown } from "@/features/notes/links";
import { type NoteUploadOutcome, uploadNoteFiles } from "@/features/notes/note-uploads";
import {
  addUploadPlaceholder,
  createUploadCard,
  takeUploadPlaceholder,
} from "@/features/notes/upload-placeholders";
import { ensureAttachmentsFolder } from "@/mutations/notes";
import { DIRECTORY_QUERY_KEYS } from "@/queries/directories";
import { FILES_QUERY_KEYS } from "@/queries/files";

export interface NoteUploadTarget {
  /** A folder picked for this upload, null for Home; the notes uploads folder when left out. */
  folderId?: string | null;
  /** Where in the rich text the files go; the caret when left out. */
  at?: number;
}

interface NoteUploadsOptions {
  richEditor: Ref<Editor | null>;
  /** Puts embed markdown into the source text at its caret, for when rich text isn't showing. */
  insertMarkdown: (blocks: string[]) => void;
}

interface Placement {
  editor: Editor | null;
  setProgress: (index: number, percent: number) => void;
}

type FailedUpload = Extract<NoteUploadOutcome, { ok: false }>;

const MANY_FAILURES_LISTED = 3;

const embedRef = (fileId: string) => ({ id: fileId, kind: LinkTargetKind.File, suffix: "" });

const isCancellation = (error: unknown) =>
  error instanceof DOMException && error.name === "AbortError";

const average = (values: readonly number[]) => {
  if (values.length === 0) return 0;

  return Math.round(values.reduce((sum, value) => sum + value, 0) / values.length);
};

/**
 * Uploads files from the note editor and puts an embed for each into the note: in rich text where
 * its placeholder card ended up, otherwise at the caret of whichever mode is showing when they
 * finish. Uploads still running when the editor closes are cancelled.
 */
export const useNoteUploads = ({ richEditor, insertMarkdown }: NoteUploadsOptions) => {
  const queryCache = useQueryCache();
  const filesToast = useAppToast("files");
  const { mutateAsync: resolveFolder } = ensureAttachmentsFolder();

  // Each running batch's per-file progress, 0 to 100.
  const batches = shallowReactive(new Map<string, number[]>());
  const controllers = new Set<AbortController>();
  let lastOutcome: UploadOutcome | null = null;

  const isUploading = computed(() => batches.size > 0);
  const allProgress = computed(() => [...batches.values()].flat());
  const fileCount = computed(() => allProgress.value.length);
  const progress = computed(() => average(allProgress.value));

  useReportUploadActivity(
    () => {
      if (!isUploading.value) return null;

      return { fileCount: fileCount.value, kind: "upload", label: null, progress: progress.value };
    },
    () => lastOutcome,
  );

  const place = (key: string, files: readonly File[], at: number | undefined): Placement => {
    const editor = richEditor.value;

    if (!editor || editor.isDestroyed) return { editor: null, setProgress: () => {} };

    const card = createUploadCard(files.map((file) => file.name));

    addUploadPlaceholder(editor, key, at ?? editor.state.selection.from, card.element);

    return { editor, setProgress: card.setProgress };
  };

  // The editor the card was drawn in may have gone with a switch to markdown and back, so the
  // embeds then go to the caret of whatever is showing now.
  const land = (key: string, placedIn: Editor | null, fileIds: string[]) => {
    const pos = placedIn ? takeUploadPlaceholder(placedIn, key) : null;

    if (fileIds.length === 0) return;

    const current = richEditor.value;

    if (!current || current.isDestroyed) {
      insertMarkdown(fileIds.map((id) => renderNoteEmbedMarkdown(embedRef(id), "")));
      return;
    }

    let at = current.state.selection.from;

    if (current === placedIn && pos !== null) at = pos;

    const paragraphs = fileIds.map((id) => ({
      content: [noteEmbedContent(embedRef(id))],
      type: "paragraph",
    }));

    current.chain().insertContentAt(at, paragraphs).run();
  };

  const reportFailures = (outcomes: NoteUploadOutcome[]) => {
    const failed = outcomes.filter(
      (outcome): outcome is FailedUpload => !outcome.ok && !isCancellation(outcome.error),
    );

    const [first] = failed;

    if (!first) return;

    if (failed.length === 1) {
      filesToast.error(`Couldn't upload ${first.file.name}`, first.error);
      return;
    }

    const names = failed.slice(0, MANY_FAILURES_LISTED).map((outcome) => outcome.file.name);
    const more = failed.length - names.length;
    let description = names.join(", ");

    if (more > 0) description += ` and ${more} more`;

    filesToast.error(`${failed.length} files couldn't be uploaded`, first.error, { description });
  };

  const refreshFolder = (folderId: string | null) => {
    const listing = folderId
      ? [...FILES_QUERY_KEYS.root, "sub-files", folderId]
      : [...FILES_QUERY_KEYS.root, "root-sub-files"];

    queryCache.invalidateQueries({ key: listing });
    queryCache.invalidateQueries({ key: [...FILES_QUERY_KEYS.root, "search-files"] });
    queryCache.invalidateQueries({ key: DIRECTORY_QUERY_KEYS.root });
  };

  // Undefined when no folder could be had; the upload then stops before sending anything.
  const findFolder = async (
    target: NoteUploadTarget,
  ): Promise<{ id: string | null } | undefined> => {
    if (target.folderId !== undefined) return { id: target.folderId };

    try {
      return { id: (await resolveFolder()).id };
    } catch (error) {
      filesToast.error("Couldn't get the folder for note uploads", error);
      return undefined;
    }
  };

  const upload = async (files: readonly File[], target: NoteUploadTarget = {}) => {
    if (files.length === 0) return;

    const key = crypto.randomUUID();
    const controller = new AbortController();
    const percents = files.map(() => 0);
    const placement = place(key, files, target.at);

    controllers.add(controller);
    batches.set(key, percents);

    const report = (file: File, percent: number) => {
      const index = files.indexOf(file);

      percents[index] = percent;
      batches.set(key, [...percents]);
      placement.setProgress(index, percent);
    };

    try {
      const folder = await findFolder(target);

      if (!folder) {
        lastOutcome = "failed";
        land(key, placement.editor, []);
        return;
      }

      const folderId = folder.id;

      const outcomes = await uploadNoteFiles(files, folderId, {
        onProgress: report,
        signal: controller.signal,
      });

      // The editor closed meanwhile, and nothing is left to put the embeds into.
      if (controller.signal.aborted) return;

      const fileIds = outcomes.flatMap((outcome) => (outcome.ok ? [outcome.fileId] : []));

      land(key, placement.editor, fileIds);
      reportFailures(outcomes);

      lastOutcome = fileIds.length === files.length ? "done" : "failed";

      if (fileIds.length > 0) refreshFolder(folderId);
    } finally {
      controllers.delete(controller);
      batches.delete(key);
    }
  };

  onScopeDispose(() => {
    for (const controller of controllers) controller.abort();
  });

  return { fileCount, isUploading, progress, upload };
};
