using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest.Services;

public static class PgBackRestDockerExtensions
{
    // For callers that need backups, where a stack without a backup container is a failure. Changes nothing.
    public static BackupStack ReadStack(this IPgBackRestDocker docker, AlexandriaDatabase database, CancellationToken cancellationToken) =>
        docker.FindStack(database, cancellationToken) ?? throw new BackupException(ComposeMounts.NoBackupContainer);
}
