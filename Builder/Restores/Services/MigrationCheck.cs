using System.Text.RegularExpressions;

namespace Builder.Restores.Services;

// Which database version the installed Alexandria knows, so a backup from a newer one is refused:
// its tables would not match what the apps expect, and nothing migrates a database backwards.
internal static partial class MigrationCheck
{
    private static readonly string[] MigrationsFolder = ["Backend", "Alexandria.Data", "Migrations"];

    // The newest migration in the source checkout the stack runs from, or null without one.
    public static string? FromSource(string sourceFolder)
    {
        var folder = Path.Combine([sourceFolder, .. MigrationsFolder]);

        if (!Directory.Exists(folder)) return null;

        return Directory.EnumerateFiles(folder, "*.cs")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => name is not null && MigrationName().IsMatch(name))
            .Max(StringComparer.Ordinal);
    }

    // Migration IDs start with their UTC time, so ordinal order is the order they were made in.
    public static bool IsNewer(string? candidate, string? known) =>
        candidate is not null && known is not null && string.CompareOrdinal(candidate, known) > 0;

    [GeneratedRegex(@"^\d{14}_\w+$")]
    private static partial Regex MigrationName();
}
