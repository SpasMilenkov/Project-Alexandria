import type { Editor } from "@tiptap/core";

import { afterEach, describe, expect, it } from "vitest";

import {
  addUploadPlaceholder,
  createUploadCard,
  takeUploadPlaceholder,
} from "@/features/notes/upload-placeholders";

import { createTestEditor } from "./test-editor";

let editor: Editor | null = null;

const open = (html: string) => {
  editor = createTestEditor(html);

  return editor;
};

afterEach(() => {
  editor?.destroy();
  editor = null;
});

describe("upload placeholders", () => {
  it("draws the card in the editor but never in the document", () => {
    const instance = open("<p>hello</p>");
    const card = createUploadCard(["a.png"]);

    addUploadPlaceholder(instance, "one", 3, card.element);

    expect(instance.view.dom.contains(card.element)).toBe(true);
    expect(instance.getHTML()).toBe("<p>hello</p>");
    expect(JSON.stringify(instance.getJSON())).not.toContain("upload");
  });

  it("follows its spot as text is typed before it", () => {
    const instance = open("<p>hello</p>");

    addUploadPlaceholder(instance, "one", 6, createUploadCard(["a.png"]).element);
    instance.commands.insertContentAt(1, "oh ");

    expect(takeUploadPlaceholder(instance, "one")).toBe(9);
  });

  it("takes the card away and forgets it", () => {
    const instance = open("<p>hello</p>");
    const card = createUploadCard(["a.png"]);

    addUploadPlaceholder(instance, "one", 3, card.element);
    takeUploadPlaceholder(instance, "one");

    expect(instance.view.dom.contains(card.element)).toBe(false);
    expect(takeUploadPlaceholder(instance, "one")).toBeNull();
  });

  it("shows each file's progress on its own row", () => {
    const card = createUploadCard(["a.png", "b.png"]);

    card.setProgress(1, 42.4);

    expect(card.element.textContent).toContain("a.png0%");
    expect(card.element.textContent).toContain("b.png42%");
  });
});
