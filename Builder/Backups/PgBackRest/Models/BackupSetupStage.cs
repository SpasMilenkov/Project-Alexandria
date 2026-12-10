namespace Builder.Backups.PgBackRest.Models;

public enum BackupSetupStage
{
    Preparing,
    Configuring,
    Restarting,
    Checking,
    BackingUp,
}
