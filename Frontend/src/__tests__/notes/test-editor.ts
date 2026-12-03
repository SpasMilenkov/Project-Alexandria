import { Editor, Node } from "@tiptap/core";

import { NoteEmbedNode } from "@/features/notes/embed-node";
import { NoteUploadPlaceholders } from "@/features/notes/upload-placeholders";

// The smallest schema the note's own nodes fit in; StarterKit isn't a direct dependency.
const Doc = Node.create({ content: "block+", name: "doc", topNode: true });

const Paragraph = Node.create({
  content: "inline*",
  group: "block",
  name: "paragraph",
  parseHTML: () => [{ tag: "p" }],
  renderHTML: () => ["p", 0],
});

const Text = Node.create({ group: "inline", name: "text" });

/** A mounted editor holding `html`, with embeds and upload placeholders. */
export const createTestEditor = (html: string) =>
  new Editor({
    content: html,
    element: document.createElement("div"),
    extensions: [Doc, Paragraph, Text, NoteEmbedNode, NoteUploadPlaceholders],
  });
