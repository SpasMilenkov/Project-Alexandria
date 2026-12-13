using System.Globalization;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest;

// Wording shared by the screens and the command.
public static class PgBackRestText
{
    public const string PassphraseWarning =
        "Without this passphrase the encrypted backups cannot be read, by you or by anyone. Keep a copy away from this machine, " +
        "for example in a password manager. It is also stored on this machine, so a dead disk does not lose it, but a copy elsewhere is what saves you then.";

    public static string Describe(BackupSetupStage stage) => stage switch
    {
        BackupSetupStage.Preparing => "Prepare the backup folder",
        BackupSetupStage.Configuring => "Configure the backup container",
        BackupSetupStage.Restarting => "Turn on archiving and restart the database",
        BackupSetupStage.Checking => "Check that changes reach the backups",
        _ => "Take the first full backup",
    };

    public static string Describe(BackupKind kind) => kind == BackupKind.Full ? "Full backup" : "Incremental backup";

    public static string Repository(BackupRepository repository) =>
        repository == BackupRepository.Bucket ? "S3 bucket" : "backup folder";

    public static string Describe(RepositoryBackup backup) => string.Create(CultureInfo.InvariantCulture,
        $"{Describe(backup.Kind).ToLowerInvariant()} in the {Repository(backup.Repository)}, {BackupText.Size(backup.StoredBytes)}");

    // Local time, since that is how the user thinks of the moment they want back.
    public static string When(DateTimeOffset moment) =>
        moment.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
