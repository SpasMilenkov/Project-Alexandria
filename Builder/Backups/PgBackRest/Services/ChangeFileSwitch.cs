using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.Status;
using Builder.Updates.Services;

namespace Builder.Backups.PgBackRest.Services;

// Moves a database that already has backups to the small change files new ones start with. The
// backups from before are kept and restore up to the moment of the switch.
public sealed class ChangeFileSwitch(IPgBackRestDocker docker, RegularBackup regular, BackupStatusReporter reporter)
{
    public bool IsNeeded(AlexandriaDatabase database, CancellationToken cancellationToken) =>
        database.Running && docker.ReadChangeFileMegabytes(database.ContainerId, cancellationToken) > PgBackRestConfig.ChangeFileMegabytes;

    // The backups from before cannot replay past the switch, so a full backup follows at once.
    public RegularBackupResult Run(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        UpdateFolder.RequireSettled(database.Folder);
        var (stack, settings, container) = regular.Open(database, cancellationToken);

        // Written again so the new timeout starts with the restart too.
        docker.SetArchiving(database.ContainerId, settings.Stanza, cancellationToken);
        docker.ShrinkChangeFiles(stack, database.ContainerId, cancellationToken);
        docker.Check(container, settings.Stanza, cancellationToken);

        var warnings = new List<string>();
        var result = reporter.RunReported(database, BackupKind.Full, () => regular.Run(database, BackupKind.Full, null, cancellationToken), warnings,
            cancellationToken);

        return result with { Warnings = [.. result.Warnings, .. warnings] };
    }
}
