using System.Globalization;
using System.Text;

namespace Builder.Backups;

// The optional name that ties a backup to an event. The text is kept as typed inside the backup;
// the folder gets a simplified form.
public static class BackupName
{
    public const int MaxLength = 60;

    // Leaves room for the project and time in a 255-byte folder name, whatever the script.
    private const int MaxFolderPartLength = 40;

    public static string? Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        if (name.Any(char.IsControl)) return "The name cannot contain control characters.";

        if (name.Trim().Length > MaxLength) return $"Keep the name to {MaxLength} characters.";

        return Simplify(name).Length == 0 ? "Use at least one letter or number in the name." : null;
    }

    public static string FolderFor(string project, DateTimeOffset createdAt, string? name)
    {
        var folder = $"{project}-{createdAt.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}";

        return string.IsNullOrWhiteSpace(name) ? folder : $"{folder}-{Simplify(name)}";
    }

    internal static string Simplify(string name)
    {
        var simplified = new StringBuilder();

        foreach (var rune in name.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                if (simplified.Length + rune.Utf16SequenceLength > MaxFolderPartLength) break;

                simplified.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else if (simplified.Length > 0 && simplified[^1] != '-' && simplified.Length < MaxFolderPartLength)
            {
                simplified.Append('-');
            }
        }

        return simplified.ToString().Trim('-');
    }
}
