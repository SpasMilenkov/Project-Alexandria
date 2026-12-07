namespace Alexandria.Data.Models.Enumerators;

/// <summary>
/// How the browser turned the file password into the AES-256-GCM key. Stored per encrypted
/// version, so a later switch to a stronger function never strands the files written before it.
/// </summary>
public enum KeyDerivation : short
{
    // 1 was PBKDF2-SHA256, retired before any real files used it. Rows still holding it can no
    // longer be decrypted, and reusing the number would make them look like Argon2id files.

    /// <summary>
    /// Argon2id with one lane: the browser runs it on a single thread, so more lanes would only
    /// help an attacker. Passes and memory are stored next to it.
    /// </summary>
    Argon2id = 2,
}
