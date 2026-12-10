namespace Builder.Upgrades.Models;

public enum UpgradeStage
{
    Building,
    Stopping,
    BackingUp,
    Restoring,
    Switching,
    MovingBackups,
    Starting,
    FullBackup,
}
