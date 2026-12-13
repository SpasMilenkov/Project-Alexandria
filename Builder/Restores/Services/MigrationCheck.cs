using System.Diagnostics;
using System.Text.RegularExpressions;
using Builder.Configuration;

namespace Builder.Restores.Services;

// Which database version the installed Alexandria knows, so a backup from a newer one is refused:
// its tables would not match what the apps expect, and nothing migrates a database backwards.
internal static partial class MigrationCheck
{
    private static readonly string[] MigrationsFolder = ["Backend", "Alexandria.Data", "Migrations"];

    // A Builder installation runs from a settings folder of its own and saves where its source is.
    // Without that record the Compose folder is the checkout, as for the repository's own files.
    public static string SourceFolder(string composeFolder)
    {
        var metadata = Path.Combine(composeFolder, "alexandria-config.json");

        if (!File.Exists(metadata)) return composeFolder;

        try
        {
            var source = InstallationConfigurationResolver.ReadMetadataFile(metadata).SourceRoot;

            return string.IsNullOrWhiteSpace(source) ? composeFolder : Path.GetFullPath(source, composeFolder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Trace.TraceWarning($"The source folder of {composeFolder} could not be read from its settings: {error.Message}");

            return composeFolder;
        }
    }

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
