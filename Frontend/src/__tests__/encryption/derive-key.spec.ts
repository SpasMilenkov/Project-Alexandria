import { webcrypto } from "node:crypto";
import { beforeAll, describe, expect, it, vi } from "vitest";

import { deriveAesKey } from "@/features/encryption/derive-key";
import { KDF_PRESETS } from "@/features/encryption/kdf-presets";

const light = KDF_PRESETS.light.parameters;

const encrypt = async (password: string, salt: Uint8Array, iv: Uint8Array, text: string) => {
  const key = await deriveAesKey(password, salt, light, "encrypt");

  return crypto.subtle.encrypt({ iv, name: "AES-GCM" }, key, new TextEncoder().encode(text));
};

describe("deriveAesKey", () => {
  // jsdom's crypto has no subtle; the browser workers this mirrors have the full Web Crypto API.
  beforeAll(() => {
    vi.stubGlobal("crypto", webcrypto);
  });

  it("rebuilds the same key from the same password, salt and parameters", async () => {
    const salt = crypto.getRandomValues(new Uint8Array(16));
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const ciphertext = await encrypt("correct horse battery staple", salt, iv, "hello");

    const key = await deriveAesKey("correct horse battery staple", salt, light, "decrypt");
    const plaintext = await crypto.subtle.decrypt({ iv, name: "AES-GCM" }, key, ciphertext);

    expect(new TextDecoder().decode(plaintext)).toBe("hello");
  });

  it("fails the tag check for a wrong password", async () => {
    const salt = crypto.getRandomValues(new Uint8Array(16));
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const ciphertext = await encrypt("correct horse battery staple", salt, iv, "hello");

    const key = await deriveAesKey("wrong horse battery staple", salt, light, "decrypt");

    await expect(
      crypto.subtle.decrypt({ iv, name: "AES-GCM" }, key, ciphertext),
    ).rejects.toMatchObject({ name: "OperationError" });
  });

  it("fails the tag check when the stored memory cost differs", async () => {
    const salt = crypto.getRandomValues(new Uint8Array(16));
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const ciphertext = await encrypt("correct horse battery staple", salt, iv, "hello");

    const key = await deriveAesKey(
      "correct horse battery staple",
      salt,
      { ...light, memoryKiB: light.memoryKiB * 2 },
      "decrypt",
    );

    await expect(
      crypto.subtle.decrypt({ iv, name: "AES-GCM" }, key, ciphertext),
    ).rejects.toMatchObject({ name: "OperationError" });
  });
});
