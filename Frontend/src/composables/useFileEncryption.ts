// composables/useFileEncryption.ts

import type { KdfParameters } from "@/features/encryption/kdf-presets";
import type {
  EncryptionWorkerError,
  EncryptionWorkerIn,
  EncryptionWorkerOut,
} from "@/workers/encryption.worker";

export type EncryptionResult = Omit<EncryptionWorkerOut, "type">;

/**
 * Spawns a short-lived encryption worker, encrypts the file, and resolves
 * with the ciphertext blob and base64-encoded AES-GCM parameters.
 *
 * The worker is always terminated after one use regardless of outcome. Aborting ends it at
 * once, even in the middle of the key derivation.
 */
export const encryptFile = (
  file: File,
  password: string,
  kdf: KdfParameters,
  signal: AbortSignal,
): Promise<EncryptionResult> =>
  new Promise((resolve, reject) => {
    const cancelled = () => new DOMException("Cancelled", "AbortError");

    if (signal.aborted) {
      reject(cancelled());
      return;
    }

    const worker = new Worker(new URL("@/workers/encryption.worker.ts", import.meta.url), {
      type: "module",
    });

    const onAbort = () => {
      worker.terminate();
      reject(cancelled());
    };

    const finish = () => {
      worker.terminate();
      signal.removeEventListener("abort", onAbort);
    };

    signal.addEventListener("abort", onAbort, { once: true });

    worker.onmessage = ({ data }: MessageEvent<EncryptionWorkerOut | EncryptionWorkerError>) => {
      finish();
      if (data.type === "done") {
        resolve(data);
      } else {
        reject(new Error(data.message ?? "Encryption failed"));
      }
    };

    worker.onerror = (e) => {
      finish();
      reject(e);
    };

    const payload: EncryptionWorkerIn = { file, kdf, password };
    worker.postMessage(payload);
  });
