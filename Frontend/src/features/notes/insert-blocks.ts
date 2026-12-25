import { clamp } from "@/utils/math";

export interface InsertedText {
  text: string;
  /** Just after the inserted blocks. */
  caret: number;
}

// Enough line breaks to end the text before the blocks with a blank line.
const breakBefore = (before: string) => {
  if (before === "" || before.endsWith("\n\n")) return "";
  if (before.endsWith("\n")) return "\n";

  return "\n\n";
};

const breakAfter = (after: string) => {
  if (after === "" || after.startsWith("\n\n")) return "";
  if (after.startsWith("\n")) return "\n";

  return "\n\n";
};

/**
 * Puts markdown blocks (embeds, one per paragraph) into `text` at `caret`, splitting a line the
 * caret is in so each block stands on its own.
 */
export const insertBlocksAt = (
  text: string,
  caret: number,
  blocks: readonly string[],
): InsertedText => {
  if (blocks.length === 0) return { caret, text };

  const at = clamp(caret, 0, text.length);
  const before = text.slice(0, at);
  const after = text.slice(at);
  const inserted = `${breakBefore(before)}${blocks.join("\n\n")}`;

  return {
    caret: before.length + inserted.length,
    text: `${before}${inserted}${breakAfter(after)}${after}`,
  };
};
