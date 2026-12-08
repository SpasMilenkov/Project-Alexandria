using System.Globalization;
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
        _ => "Start Alexandria",
    };

    public static string Summary(UpgradeResult result) => string.Create(CultureInfo.InvariantCulture,
        $"Postgres {result.FromVersion} is now Postgres {result.ToVersion}. All {result.Rows:N0} rows in {result.Tables} tables arrived.");

    public static string OldVolume(UpgradeResult result) =>
        $"The old database is still in the volume {result.OldVolume}. Once you are happy with the upgrade, remove it with: docker volume rm {result.OldVolume}";
}
