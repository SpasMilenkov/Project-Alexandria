import { Decoration, Extension, isProseMirrorReplaceStep } from "@tiptap/core";

interface TypedRange {
  from: number;
  to: number;
}

// Anything longer is a paste or an autocompletion rather than a keystroke.
const MAX_TYPED_CHARACTERS = 2;

/**
 * The text a single keystroke added: one step that inserts a little plain text without replacing
 * anything. Pastes, deletions, input rules and typing over a selection are left alone.
 */
export const typedRange = (steps: readonly unknown[]): TypedRange | null => {
  if (steps.length !== 1) return null;

  const [step] = steps;

  if (!isProseMirrorReplaceStep(step) || step.from !== step.to) return null;

  const { content } = step.slice;
  const text = content.firstChild;

  if (content.childCount !== 1 || !text?.isText || content.size > MAX_TYPED_CHARACTERS) return null;

  return { from: step.from, to: step.from + content.size };
};

interface TypedTextStorage {
  typed: TypedRange | null;
  keystrokes: number;
}

/**
 * Marks the character just typed with `note-typed`, so it can fade in while the gliding caret moves
 * past it instead of appearing in full ahead of it. The mark moves to the next keystroke's text and
 * is dropped by any other edit or a caret move, so it never lingers on older text.
 *
 * While typing runs on, ProseMirror can keep the same span and swap its text, and a CSS animation
 * never replays on an element that already ran it. Alternating `note-typed-0` and `note-typed-1`
 * changes the animation's name each keystroke, which restarts it on a reused span too.
 */
export const NoteTypedText = Extension.create<Record<string, never>, TypedTextStorage>({
  addDecorations() {
    const { editor, storage } = this;

    return {
      create: () => {
        if (!storage.typed) return [];

        const parity = storage.keystrokes % 2;

        return [
          Decoration.Inline(storage.typed.from, storage.typed.to, {
            class: `note-typed note-typed-${parity}`,
          }),
        ];
      },

      shouldUpdate: ({ tr }) => {
        if (!tr.docChanged && !tr.selectionSet) return false;

        // IME composition rewrites its own text node; wrapping part of it would interrupt it.
        storage.typed = editor.view.composing ? null : typedRange(tr.steps);

        if (storage.typed) storage.keystrokes += 1;

        return true;
      },
    };
  },

  addStorage: () => ({ keystrokes: 0, typed: null }),

  name: "noteTypedText",
});
