using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Builder.Backups.PgBackRest.Services;

// Six groups of five, about 150 bits, from letters and digits that cannot be mistaken for each other.
public static class BackupPassphrase
{
    private const string Alphabet = "abcdefghijkmnpqrstuvwxyz23456789";
    private const int Groups = 6;
    private const int GroupLength = 5;

    // Shortest passphrase accepted for backups made elsewhere, which may not come from here.
    private const int MinimumLength = 16;

    public static string Generate() => string.Join('-', Enumerable.Range(0, Groups)
        .Select(_ => RandomNumberGenerator.GetString(Alphabet, GroupLength)));

    // Exact, because recovery uses the passphrase exactly as typed, so a copy that only matches loosely
    // would fail when it is needed.
    public static bool Matches(string expected, string typed) => CryptographicOperations.FixedTimeEquals(
        MemoryMarshal.AsBytes(expected.AsSpan()), MemoryMarshal.AsBytes(typed.AsSpan()));

    // For a passphrase from another machine, which is used exactly as typed.
    public static string? Validate(string typed)
    {
        if (typed.Length < MinimumLength) return $"A passphrase has at least {MinimumLength} characters.";

        if (typed.Any(char.IsControl) || typed != typed.Trim()) return "The passphrase cannot start or end with a space or hold control characters.";

        return null;
    }
}
