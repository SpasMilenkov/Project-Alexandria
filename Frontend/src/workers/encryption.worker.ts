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
  ciphertext: ArrayBuffer;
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

const toBase64 = (buf: ArrayBuffer): string => btoa(String.fromCharCode(...new Uint8Array(buf)));

self.onmessage = async ({ data }: MessageEvent<EncryptionWorkerIn>) => {
  try {
    const { file, password, kdf } = data;

    const salt = crypto.getRandomValues(new Uint8Array(16));
    const iv = crypto.getRandomValues(new Uint8Array(12));

    const key = await deriveAesKey(password, salt, kdf, "encrypt");

    const plaintext = await file.arrayBuffer();

    // Web Crypto appends the 16-byte auth tag to the ciphertext output.
    const ciphertextWithTag = await crypto.subtle.encrypt({ iv, name: "AES-GCM" }, key, plaintext);

    const ciphertext = ciphertextWithTag.slice(0, -16);
    const authTag = ciphertextWithTag.slice(-16);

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

    // Transfer the ciphertext ArrayBuffer to avoid copying large files.
    self.postMessage(result, [ciphertext]);
  } catch (err: any) {
    const error: EncryptionWorkerError = { message: err.message, type: "error" };
    self.postMessage(error);
  }
};
