// Mirrors the backend's KeyDerivation: how the browser turned a file password into its key.
// 1 was PBKDF2-SHA256, retired before any real files used it.
export enum KeyDerivation {
  Argon2id = 2,
}
