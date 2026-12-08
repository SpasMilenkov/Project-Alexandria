import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import type * as UploadBatches from "@/features/upload/upload-batches";

import { NameTakenAction } from "@/enums";
import { localPreviewUrl, releaseLocalPreviews } from "@/features/notes/local-previews";
import { uploadNoteFiles } from "@/features/notes/note-uploads";

const { mockFinalize, mockHash, mockSend } = vi.hoisted(() => ({
  mockFinalize: vi.fn(),
  mockHash: vi.fn(),
  mockSend: vi.fn(),
}));

vi.mock("@/features/upload/hash-pool", () => ({ hashFile: mockHash }));

vi.mock("@/features/upload/upload-batches", async (importOriginal) => {
  const actual = await importOriginal<typeof UploadBatches>();

  return { ...actual, finalizeUpload: mockFinalize, sendUpload: mockSend };
});

const file = (name: string, type = "image/png") => new File(["bytes"], name, { type });

describe("uploadNoteFiles", () => {
  beforeEach(() => {
    // jsdom has no object URLs.
    Object.assign(URL, { createObjectURL: vi.fn(() => "blob:local"), revokeObjectURL: vi.fn() });

    mockHash.mockResolvedValue("a".repeat(64));
    mockSend.mockImplementation(({ request }) =>
      Promise.resolve(`upload-${request.contentLength}`),
    );
    mockFinalize.mockImplementation(({ fileName }) => Promise.resolve(`id-${fileName}`));
  });

  afterEach(() => {
    releaseLocalPreviews();
    vi.clearAllMocks();
  });

  it("saves every file as a new unencrypted file in the chosen folder", async () => {
    const outcomes = await uploadNoteFiles([file("a.png"), file("b.png")], "folder-1", {
      signal: new AbortController().signal,
    });

    expect(outcomes.map((outcome) => outcome.ok && outcome.fileId)).toEqual([
      "id-a.png",
      "id-b.png",
    ]);

    for (const [request] of mockFinalize.mock.calls) {
      expect(request).toMatchObject({
        directoryId: "folder-1",
        ifNameTaken: NameTakenAction.KeepBoth,
        isEncrypted: false,
      });
    }
  });

  it("keeps the given order when files finish out of order", async () => {
    let releaseFirst = () => {};

    mockFinalize.mockImplementationOnce(
      ({ fileName }) =>
        new Promise((resolve) => {
          releaseFirst = () => resolve(`id-${fileName}`);
        }),
    );

    const pending = uploadNoteFiles([file("slow.png"), file("fast.png")], null, {
      signal: new AbortController().signal,
    });

    await vi.waitFor(() => expect(mockFinalize).toHaveBeenCalledTimes(2));
    releaseFirst();

    const outcomes = await pending;

    expect(outcomes.map((outcome) => outcome.file.name)).toEqual(["slow.png", "fast.png"]);
  });

  it("reports one failed file without failing the others", async () => {
    mockFinalize.mockImplementationOnce(() => Promise.reject(new Error("Rejected")));

    const outcomes = await uploadNoteFiles([file("bad.png"), file("good.png")], null, {
      signal: new AbortController().signal,
    });

    expect(outcomes[0]).toMatchObject({ ok: false });
    expect(outcomes[1]).toMatchObject({ fileId: "id-good.png", ok: true });
  });

  it("fails a file whose save returned no ID, since it can't be embedded", async () => {
    mockFinalize.mockResolvedValueOnce(null);

    const [outcome] = await uploadNoteFiles([file("a.png")], null, {
      signal: new AbortController().signal,
    });

    expect(outcome.ok).toBe(false);
  });

  it("marks files never started as cancelled when the signal is already aborted", async () => {
    const controller = new AbortController();

    controller.abort();

    const [outcome] = await uploadNoteFiles([file("a.png")], null, { signal: controller.signal });

    expect(outcome.ok).toBe(false);
    expect(mockSend).not.toHaveBeenCalled();
  });

  it("remembers a drawable picture for its embed, but not other files", async () => {
    await uploadNoteFiles([file("a.png"), file("b.heic", "image/heic")], null, {
      signal: new AbortController().signal,
    });

    expect(localPreviewUrl("id-a.png")).toBe("blob:local");
    expect(localPreviewUrl("id-b.heic")).toBeNull();
  });

  it("reports overall progress ending at 100", async () => {
    const onProgress = vi.fn();

    mockSend.mockImplementation(({ onInitialized, onProgress: sending }) => {
      onInitialized();
      sending(50);

      return Promise.resolve("upload-1");
    });

    await uploadNoteFiles([file("a.png")], null, {
      onProgress,
      signal: new AbortController().signal,
    });

    expect(onProgress.mock.calls.map(([, percent]) => percent)).toEqual([10, 52.5, 100]);
  });
});
