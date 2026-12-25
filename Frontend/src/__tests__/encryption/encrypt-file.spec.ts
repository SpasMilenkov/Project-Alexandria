import { webcrypto } from "node:crypto";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import type {
  EncryptionWorkerError,
  EncryptionWorkerIn,
  EncryptionWorkerOut,
} from "@/workers/encryption.worker";

import { encryptFile } from "@/composables/useFileEncryption";
import { deriveAesKey } from "@/features/encryption/derive-key";
import { KDF_PRESETS } from "@/features/encryption/kdf-presets";
import {
  ENCRYPTION_MAX_FILE_SIZE,
  runEncryptedUploadWindow,
} from "@/features/upload/upload-batches";

type Reply = EncryptionWorkerOut | EncryptionWorkerError;

const light = KDF_PRESETS.light.parameters;

describe("encryptFile", () => {
  const workers: FakeWorker[] = [];

  class FakeWorker {
    postMessage = vi.fn();
    terminate = vi.fn();

    constructor() {
      workers.push(this);
    }
  }

  beforeEach(() => {
    workers.length = 0;
    vi.stubGlobal("Worker", FakeWorker);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("ends the worker at once when the upload is cancelled", async () => {
    const controller = new AbortController();
    const result = encryptFile(new File(["x"], "a.txt"), "password", light, controller.signal);

    controller.abort();

    await expect(result).rejects.toMatchObject({ name: "AbortError" });
    expect(workers[0]!.terminate).toHaveBeenCalledTimes(1);
  });

  it("starts no worker for an upload that is already cancelled", async () => {
    await expect(
      encryptFile(new File(["x"], "a.txt"), "password", light, AbortSignal.abort()),
    ).rejects.toMatchObject({ name: "AbortError" });
    expect(workers).toHaveLength(0);
  });
});

describe("encryption worker", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("returns ciphertext and tag that decrypt to the original file", async () => {
    const scope = {
      onmessage: undefined as ((event: { data: EncryptionWorkerIn }) => Promise<void>) | undefined,
      postMessage: vi.fn<(reply: Reply) => void>(),
    };
    vi.stubGlobal("crypto", webcrypto);
    vi.stubGlobal("self", scope);
    await import("@/workers/encryption.worker");

    const text = "a file worth keeping";
    const file = { arrayBuffer: () => Promise.resolve(new TextEncoder().encode(text).buffer) };
    await scope.onmessage!({ data: { file: file as File, kdf: light, password: "password" } });

    const reply = scope.postMessage.mock.calls[0]![0] as EncryptionWorkerOut;
    const bytes = (base64: string) => Uint8Array.from(atob(base64), (char) => char.charCodeAt(0));
    const ciphertext = await new Promise<ArrayBuffer>((resolve) => {
      const reader = new FileReader();
      reader.onload = () => resolve(reader.result as ArrayBuffer);
      reader.readAsArrayBuffer(reply.ciphertext);
    });
    const key = await deriveAesKey("password", bytes(reply.salt), light, "decrypt");
    const plaintext = await crypto.subtle.decrypt(
      { iv: bytes(reply.iv), name: "AES-GCM" },
      key,
      new Uint8Array([...new Uint8Array(ciphertext), ...bytes(reply.authTag)]),
    );

    expect(reply.ciphertext.size).toBe(text.length);
    expect(new TextDecoder().decode(plaintext)).toBe(text);
  });
});

describe("runEncryptedUploadWindow", () => {
  const mostAtOnce = async (sizes: number[]) => {
    let active = 0;
    let most = 0;
    await runEncryptedUploadWindow(
      sizes,
      async () => {
        active += 1;
        most = Math.max(most, active);
        await Promise.resolve();
        active -= 1;
      },
      (size) => size,
    );
    return most;
  };

  it("runs large files in turn and small ones side by side", async () => {
    expect(await mostAtOnce(Array(4).fill(ENCRYPTION_MAX_FILE_SIZE))).toBe(1);
    expect(await mostAtOnce(Array(6).fill(1024))).toBe(4);
  });
});
