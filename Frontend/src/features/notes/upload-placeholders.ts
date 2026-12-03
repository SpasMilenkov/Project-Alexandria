import { Decoration, type Editor, Extension } from "@tiptap/core";

const NAME = "noteUploadPlaceholders";

interface Placeholder {
  element: HTMLElement;
  pos: number;
}

// Kept beside the editor rather than in the document, so a placeholder can never reach the
// markdown, a draft, the clipboard or the undo history.
const placeholdersByEditor = new WeakMap<Editor, Map<string, Placeholder>>();

const placeholdersOf = (editor: Editor) => {
  let placeholders = placeholdersByEditor.get(editor);

  if (!placeholders) {
    placeholders = new Map();
    placeholdersByEditor.set(editor, placeholders);
  }

  return placeholders;
};

const redraw = (editor: Editor) => {
  if (!editor.isDestroyed) editor.view.dispatch(editor.state.tr.setMeta(NAME, true));
};

/**
 * Draws a card for each upload in progress where its files will land. The card follows that spot
 * as the text around it changes, and the uploads put their embeds wherever it ends up.
 */
export const NoteUploadPlaceholders = Extension.create({
  addDecorations() {
    const { editor } = this;

    return {
      create: () =>
        [...placeholdersOf(editor)].map(([key, { element, pos }]) =>
          Decoration.Widget(pos, () => element, { key, side: -1 }),
        ),

      shouldUpdate: ({ tr }) => {
        const placeholders = placeholdersOf(editor);

        if (tr.docChanged) {
          for (const placeholder of placeholders.values()) {
            placeholder.pos = tr.mapping.map(placeholder.pos, -1);
          }
        }

        return placeholders.size > 0 || Boolean(tr.getMeta(NAME));
      },
    };
  },

  name: NAME,
});

export const addUploadPlaceholder = (
  editor: Editor,
  key: string,
  pos: number,
  element: HTMLElement,
) => {
  placeholdersOf(editor).set(key, { element, pos });
  redraw(editor);
};

/** Takes the placeholder away and says where it was, or null when the editor no longer has it. */
export const takeUploadPlaceholder = (editor: Editor, key: string): number | null => {
  const placeholders = placeholdersOf(editor);
  const placeholder = placeholders.get(key);

  if (!placeholder) return null;

  placeholders.delete(key);
  redraw(editor);

  if (editor.isDestroyed) return null;

  return Math.min(placeholder.pos, editor.state.doc.content.size);
};

export interface UploadCard {
  element: HTMLElement;
  /** Shows how far one of the card's files has got, by its index in the batch. */
  setProgress: (index: number, percent: number) => void;
}

const span = (className: string, text = "") => {
  const element = document.createElement("span");

  element.className = className;
  element.textContent = text;

  return element;
};

/** The card a placeholder shows: one row per file with its name and a progress bar. */
export const createUploadCard = (names: readonly string[]): UploadCard => {
  const element = span(
    "my-2 block space-y-2 rounded-lg border border-dashed border-gray-300 bg-gray-500/5 px-3 py-2 dark:border-gray-600",
  );

  element.contentEditable = "false";
  element.setAttribute("role", "status");
  element.setAttribute("aria-label", "Uploading");

  const rows = names.map((name) => {
    const row = span("block");
    const line = span("flex items-center gap-2 text-sm");
    const label = span("min-w-0 flex-1 truncate text-gray-900 dark:text-gray-100", name);
    const percent = span("tabular-nums text-xs text-gray-500 dark:text-gray-500", "0%");
    const track = span("mt-1 block h-1 overflow-hidden rounded-full bg-gray-200 dark:bg-gray-700");
    const bar = span("block h-full rounded-full bg-primary transition-[width] duration-200");

    bar.style.width = "0%";
    line.append(label, percent);
    track.append(bar);
    row.append(line, track);
    element.append(row);

    return { bar, percent };
  });

  const setProgress = (index: number, value: number) => {
    const row = rows[index];

    if (!row) return;

    const rounded = `${Math.round(value)}%`;

    row.bar.style.width = rounded;
    row.percent.textContent = rounded;
  };

  return { element, setProgress };
};
