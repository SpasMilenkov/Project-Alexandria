import { KeyDerivation } from "@/enums/key-derivation";

// Every device that opens a file pays its key derivation cost again, so the preset is chosen for
// the slowest device that will ever open the file, not the one uploading it.
export type KdfPresetId = "standard" | "light";

export interface KdfParameters {
  kdfVersion: KeyDerivation;
  iterations: number;
  memoryKiB: number;
}

interface KdfPreset {
  label: string;
  description: string;
  parameters: KdfParameters;
}

export const DEFAULT_KDF_PRESET: KdfPresetId = "standard";

// Light is OWASP's Argon2id minimum. The backend rejects anything below it or above 256 MiB and
// 10 passes.
export const KDF_PRESETS: Record<KdfPresetId, KdfPreset> = {
  light: {
    description: "Opens quicker on older phones and still resists cracking well.",
    label: "Light",
    parameters: { iterations: 2, kdfVersion: KeyDerivation.Argon2id, memoryKiB: 19 * 1024 },
  },
  standard: {
    description: "Hardest to crack. Opening can take a few seconds on older phones.",
    label: "Standard",
    parameters: { iterations: 3, kdfVersion: KeyDerivation.Argon2id, memoryKiB: 64 * 1024 },
  },
};

export const KDF_PRESET_IDS: KdfPresetId[] = ["standard", "light"];
