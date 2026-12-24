// AES-256-GCM encryption with a key derived from the password by Argon2id (128-bit salt,
// 96-bit IV). The auth tag (16 bytes) is split from the ciphertext tail for separate DB storage.

import type { KeyDerivation } from "@/enums/key-derivation";
import type { KdfParameters } from "@/features/encryption/kdf-presets";

import { deriveAesKey } from "@/features/encryption/derive-key";

export interface EncryptionWorkerIn {
  file: File;
  password: string;
  kdf: KdfParameters;
}

export interface EncryptionWorkerOut {
  type: "done";
  ciphertext: Blob;
  iv: string;
  salt: string;
  authTag: string;
  kdfVersion: KeyDerivation;
  iterations: number;
  memoryKiB: number;
}

export interface EncryptionWorkerError {
  type: "error";
  message: string;
}

const AUTH_TAG_BYTES = 16;

const toBase64 = (buf: ArrayBuffer): string => btoa(String.fromCharCode(...new Uint8Array(buf)));

self.onmessage = async ({ data }: MessageEvent<EncryptionWorkerIn>) => {
  try {
    const { file, password, kdf } = data;

    const salt = crypto.getRandomValues(new Uint8Array(16));
    const iv = crypto.getRandomValues(new Uint8Array(12));

    const key = await deriveAesKey(password, salt, kdf, "encrypt");

    // Web Crypto appends the 16-byte auth tag to the ciphertext output.
    const ciphertextWithTag = await crypto.subtle.encrypt(
      { iv, name: "AES-GCM" },
      key,
      await file.arrayBuffer(),
    );

    // Built here so that ending the worker frees its buffers. A buffer handed to the page would
    // stay in memory beside the Blob until the garbage collector gets to it.
    const ciphertext = new Blob([
      new Uint8Array(ciphertextWithTag, 0, ciphertextWithTag.byteLength - AUTH_TAG_BYTES),
    ]);
    const authTag = ciphertextWithTag.slice(-AUTH_TAG_BYTES);

    const result: EncryptionWorkerOut = {
      authTag: toBase64(authTag),
      ciphertext,
      iterations: kdf.iterations,
      iv: toBase64(iv.buffer),
      kdfVersion: kdf.kdfVersion,
      memoryKiB: kdf.memoryKiB,
      salt: toBase64(salt.buffer),
      type: "done",
    };

    self.postMessage(result);
  } catch (err: any) {
    const error: EncryptionWorkerError = { message: err.message, type: "error" };
    self.postMessage(error);
  }
};
