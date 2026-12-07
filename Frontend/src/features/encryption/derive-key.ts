import { argon2id } from "hash-wasm";

// Only the workers import this file, so the Argon2 WASM stays out of the main bundle.

// The WASM runs on a single thread, so extra lanes would add no cost for the browser while an
// attacker computes them in parallel.
const ARGON2_PARALLELISM = 1;
const AES_KEY_BYTES = 32;

export interface Argon2Parameters {
  iterations: number;
  memoryKiB: number;
}

export const deriveAesKey = async (
  password: string,
  salt: Uint8Array,
  parameters: Argon2Parameters,
  usage: "encrypt" | "decrypt",
): Promise<CryptoKey> => {
  const raw = await argon2id({
    hashLength: AES_KEY_BYTES,
    iterations: parameters.iterations,
    memorySize: parameters.memoryKiB,
    outputType: "binary",
    parallelism: ARGON2_PARALLELISM,
    password,
    salt,
  });

  const keyBytes = new Uint8Array(raw);
  raw.fill(0);

  try {
    return await crypto.subtle.importKey("raw", keyBytes, { name: "AES-GCM" }, false, [usage]);
  } finally {
    keyBytes.fill(0);
  }
};
