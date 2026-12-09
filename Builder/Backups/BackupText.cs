using System.Globalization;
using Builder.Backups.Models;

namespace Builder.Backups;

// Wording shared by the screen and the command.
public static class BackupText
{
    public const string FilesNotIncluded = "This covers the database only. Uploaded files are not included.";

    public static string Describe(BackupStage stage) => stage switch
    {
        BackupStage.Preparing => "Check free space",
        BackupStage.Dumping => "Copy the database",
        BackupStage.Testing => "Test the copy by restoring it",
        _ => "Save the backup",
    };

    public static string Describe(AlexandriaDatabase database) =>
        database.Running ? database.Project : database.Project + " (not running)";

    public static string Contents(BackupResult result) => string.Create(CultureInfo.InvariantCulture,
        $"{result.Rows:N0} rows in {result.Tables} tables, {Size(result.SizeBytes)}");

    // Decimal units, as the rest of Alexandria shows sizes.
    public static string Size(long bytes)
    {
        string[] units = ["bytes", "kB", "MB", "GB", "TB"];
        var value = (double)bytes;
        var unit = 0;

        while (value >= 1000 && unit < units.Length - 1)
        {
            value /= 1000;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{value:0.#} {units[unit]}");
    }
}
