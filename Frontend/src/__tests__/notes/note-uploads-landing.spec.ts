import type * as Colada from "@pinia/colada";
import type { Editor } from "@tiptap/core";

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { type EffectScope, effectScope, shallowRef } from "vue";

import type { NoteUploadOutcome } from "@/features/notes/note-uploads";

import { useNoteUploads } from "@/composables/useNoteUploads";

import { createTestEditor } from "./test-editor";

const { mockError, mockResolveFolder, mockUpload } = vi.hoisted(() => ({
  mockError: vi.fn(),
  mockResolveFolder: vi.fn(),
  mockUpload: vi.fn(),
}));

vi.mock("@pinia/colada", async (importOriginal) => ({
  ...(await importOriginal<typeof Colada>()),
  useQueryCache: () => ({ invalidateQueries: vi.fn() }),
}));
vi.mock("@/composables/useAppToast", () => ({ useAppToast: () => ({ error: mockError }) }));
vi.mock("@/composables/useReportUploadActivity", () => ({ useReportUploadActivity: vi.fn() }));
vi.mock("@/mutations/notes", () => ({
  ensureAttachmentsFolder: () => ({ mutateAsync: mockResolveFolder }),
}));
vi.mock("@/features/notes/note-uploads", () => ({ uploadNoteFiles: mockUpload }));

const file = (name: string) => new File(["x"], name, { type: "image/png" });

const saved = (files: readonly File[]): NoteUploadOutcome[] =>
  files.map((entry) => ({ file: entry, fileId: `id-${entry.name}`, ok: true }));

let scope: EffectScope = effectScope();
let editor: Editor | null = null;

const setUp = (html: string | null) => {
  editor = html === null ? null : createTestEditor(html);

  const richEditor = shallowRef(editor);
  const insertMarkdown = vi.fn();

  scope = effectScope();

  const uploads = scope.run(() => useNoteUploads({ insertMarkdown, richEditor }))!;

  return { insertMarkdown, richEditor, uploads };
};

describe("useNoteUploads", () => {
  beforeEach(() => {
    mockResolveFolder.mockResolvedValue({ id: "attachments", name: "Attachments" });
    mockUpload.mockImplementation((files: File[]) => Promise.resolve(saved(files)));
  });

  afterEach(() => {
    scope.stop();
    editor?.destroy();
    vi.clearAllMocks();
  });

  it("puts one embed per file, in order, where the files were placed", async () => {
    const { uploads } = setUp("<p>before after</p>");

    await uploads.upload([file("a.png"), file("b.png")], { at: 8 });

    const json = JSON.stringify(editor!.getJSON());

    expect(json.indexOf("id-a.png")).toBeGreaterThan(json.indexOf("before"));
    expect(json.indexOf("id-b.png")).toBeGreaterThan(json.indexOf("id-a.png"));
    expect(json.indexOf("after")).toBeGreaterThan(json.indexOf("id-b.png"));
    expect(mockUpload).toHaveBeenCalledWith(expect.any(Array), "attachments", expect.anything());
  });

  it("lands where the placeholder moved to while the files were uploading", async () => {
    const { uploads } = setUp("<p>end</p>");
    let finish = (_outcomes: NoteUploadOutcome[]) => {};

    mockUpload.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finish = resolve;
        }),
    );

    const running = uploads.upload([file("a.png")], { at: 4 });

    await vi.waitFor(() => expect(mockUpload).toHaveBeenCalled());
    editor!.commands.insertContentAt(1, "the ");
    finish(saved([file("a.png")]));
    await running;

    expect(editor!.getText()).toContain("the end");
    expect(JSON.stringify(editor!.getJSON())).toContain("id-a.png");
  });

  it("writes markdown when rich text isn't showing", async () => {
    const { insertMarkdown, uploads } = setUp(null);

    await uploads.upload([file("a.png")]);

    expect(insertMarkdown).toHaveBeenCalledWith(["![](alexandria://file/id-a.png)"]);
  });

  it("uploads to Home without asking for the uploads folder", async () => {
    const { uploads } = setUp(null);

    await uploads.upload([file("a.png")], { folderId: null });

    expect(mockResolveFolder).not.toHaveBeenCalled();
    expect(mockUpload).toHaveBeenCalledWith(expect.any(Array), null, expect.anything());
  });

  it("names a failed file and embeds the rest", async () => {
    const { insertMarkdown, uploads } = setUp(null);

    mockUpload.mockImplementationOnce(([bad, good]: File[]) =>
      Promise.resolve([
        { error: new Error("Rejected"), file: bad, ok: false },
        { file: good, fileId: "id-good", ok: true },
      ]),
    );

    await uploads.upload([file("bad.png"), file("good.png")]);

    expect(mockError).toHaveBeenCalledWith("Couldn't upload bad.png", expect.any(Error));
    expect(insertMarkdown).toHaveBeenCalledWith(["![](alexandria://file/id-good)"]);
  });

  it("sends nothing when there is no folder to upload into", async () => {
    const { uploads } = setUp("<p>text</p>");

    mockResolveFolder.mockRejectedValueOnce(new Error("Offline"));

    await uploads.upload([file("a.png")]);

    expect(mockUpload).not.toHaveBeenCalled();
    expect(mockError).toHaveBeenCalledOnce();
    expect(editor!.view.dom.querySelector("[role=status]")).toBeNull();
  });

  it("cancels running uploads and inserts nothing once the editor closes", async () => {
    const { insertMarkdown, uploads } = setUp(null);
    let signal: AbortSignal | undefined = undefined;

    mockUpload.mockImplementationOnce(
      (files: File[], _folder: string, options: { signal: AbortSignal }) =>
        new Promise((resolve) => {
          signal = options.signal;
          options.signal.addEventListener("abort", () => resolve(saved(files)));
        }),
    );

    const running = uploads.upload([file("a.png")]);

    await vi.waitFor(() => expect(signal).toBeDefined());
    expect(uploads.isUploading.value).toBe(true);

    scope.stop();
    await running;

    expect(signal!.aborted).toBe(true);
    expect(insertMarkdown).not.toHaveBeenCalled();
  });
});
