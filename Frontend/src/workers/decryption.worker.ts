// AES-256-GCM decryption with the key rebuilt from the password and the Argon2id parameters the
// file was encrypted with. The 16-byte auth tag is reattached to the ciphertext tail before
// passing to SubtleCrypto, which expects them combined.

import { KeyDerivation } from "@/enums/key-derivation";
import { deriveAesKey } from "@/features/encryption/derive-key";

export interface DecryptionWorkerIn {
  ciphertext: ArrayBuffer; // raw ciphertext WITHOUT the auth tag
  password: string;
  iv: string; // base64, 96-bit nonce
  salt: string; // base64, 128-bit Argon2id salt
  authTag: string; // base64, 128-bit GCM auth tag stored separately
  kdfVersion: KeyDerivation | null;
  iterations: number | null;
  memoryKiB: number | null;
}

export interface DecryptionWorkerOut {
  type: "done";
  plaintext: ArrayBuffer;
}

export interface DecryptionWorkerError {
  type: "error";
  message: string;
}

const fromBase64 = (b64: string): Uint8Array => {
  const binary = atob(b64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return bytes;
};

// A wrong password fails the GCM tag check; anything else is reported as it is.
const describeFailure = (err: any): string => {
  if (err instanceof DOMException && err.name === "OperationError") {
    return "Incorrect password, please try again";
  }

  return err?.message ?? "Decryption failed";
};

self.onmessage = async ({ data }: MessageEvent<DecryptionWorkerIn>) => {
  try {
    const { ciphertext, password, kdfVersion, iterations, memoryKiB } = data;

    if (kdfVersion !== KeyDerivation.Argon2id || iterations === null || memoryKiB === null) {
      throw new Error("This file was encrypted with a retired method and can no longer be opened");
    }

    const iv = fromBase64(data.iv);
    const salt = fromBase64(data.salt);
    const authTag = fromBase64(data.authTag);

    const key = await deriveAesKey(password, salt, { iterations, memoryKiB }, "decrypt");

    // Web Crypto's AES-GCM decrypt expects ciphertext + 16-byte auth tag appended.
    // The backend stores them separately, so we reattach before decrypting.
    const combined = new Uint8Array(ciphertext.byteLength + authTag.byteLength);
    combined.set(new Uint8Array(ciphertext), 0);
    combined.set(authTag, ciphertext.byteLength);

    const plaintext = await crypto.subtle.decrypt({ iv, name: "AES-GCM" }, key, combined);

    const result: DecryptionWorkerOut = { plaintext, type: "done" };
    // Transfer the plaintext buffer to avoid copying large files back to main thread.
    self.postMessage(result, [plaintext]);
  } catch (err: any) {
    const error: DecryptionWorkerError = { message: describeFailure(err), type: "error" };
    self.postMessage(error);
  }
};
