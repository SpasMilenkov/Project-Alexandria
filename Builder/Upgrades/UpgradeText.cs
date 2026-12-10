using System.Globalization;
using Builder.Backups.PgBackRest;
using Builder.Backups.PgBackRest.Models;
using Builder.Upgrades.Models;

namespace Builder.Upgrades;

// Wording shared by the screen and the command.
public static class UpgradeText
{
    public static string Describe(UpgradeStage stage) => stage switch
    {
        UpgradeStage.Building => "Build the new database image",
        UpgradeStage.Stopping => "Stop Alexandria",
        UpgradeStage.BackingUp => "Back up the database and test the copy",
        UpgradeStage.Restoring => "Load the backup into the new version",
        UpgradeStage.Switching => "Switch to the new version",
        UpgradeStage.MovingBackups => "Move regular backups to the new version",
        UpgradeStage.Starting => "Start Alexandria",
        _ => "Take a full backup of the new version",
    };

    public const string TryMoveAgain = "Upgrade the database again, from the welcome screen or with --upgrade database, to try once more.";

    public const string BackupsBehind =
        "Regular backups still follow the previous Postgres version, so changes are not backed up. Moving them restarts the database once.";

    public static string Describe(BackupMoveStage stage) => stage == BackupMoveStage.Moving
        ? "Move regular backups to this Postgres version"
        : "Take a full backup";

    public static string Moved(RegularBackupResult result) =>
        "Regular backups follow this Postgres version again. Saved: " + string.Join(", ", result.Backups.Select(PgBackRestText.Describe)) + ".";

    public static string Summary(UpgradeResult result) => string.Create(CultureInfo.InvariantCulture,
        $"Postgres {result.FromVersion} is now Postgres {result.ToVersion}. All {result.Rows:N0} rows in {result.Tables} tables arrived.");

    public static string OldVolume(UpgradeResult result) =>
        $"The old database is still in the volume {result.OldVolume}. Once you are happy with the upgrade, remove it with: docker volume rm {result.OldVolume}";
}
