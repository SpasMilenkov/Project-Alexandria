using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.Status;

// The newest backup in one repository. Null times mean the repository holds none yet.
public sealed record BackupStatusCopy
{
    public required BackupRepository Repository { get; init; }
    public DateTimeOffset? LastBackupAt { get; init; }
    public BackupKind? Kind { get; init; }
}
