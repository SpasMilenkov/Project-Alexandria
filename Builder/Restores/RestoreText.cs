using System.Globalization;
using Builder.Restores.Models;

namespace Builder.Restores;

// Wording shared by the screens.
public static class RestoreText
{
    public const string FilesMayDiffer =
        "Files uploaded since the backup are still stored but no longer listed, and files deleted since then are listed again. " +
        "Uploaded files are not part of database backups.";

    public const string WhenStopped =
        "Not running, maybe broken. It can still be restored, and stays stopped if the restore fails. A stopped database cannot tell its " +
        "logins, so the restored one keeps the backup's. A backup folder only works if the database can still start.";

    public static string Describe(RestoreStage stage) => stage switch
    {
        RestoreStage.Preparing => "Check the backup and the free space",
        RestoreStage.Stopping => "Stop Alexandria",
        RestoreStage.Keeping => "Keep a copy of the current database",
        RestoreStage.Restoring => "Restore the backup",
        RestoreStage.Checking => "Check the restored database",
        RestoreStage.Starting => "Start Alexandria",
        _ => "Take a full backup of the restored database",
    };

    public static string Summary(RestoreResult result) => string.Create(CultureInfo.InvariantCulture,
        $"The database is restored: {result.Rows:N0} rows in {result.Tables} tables.");

    public static string KeptVolume(RestoreResult result) =>
        $"The database from before the restore is in the volume {result.KeptVolume}. Once you are happy, remove it with: docker volume rm {result.KeptVolume}";
}
