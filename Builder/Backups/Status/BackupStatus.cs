namespace Builder.Backups.Status;

// What the Builder tells the server about a stack's regular backups, through a file the API mounts
// read-only. It holds no keys, passphrase, bucket address, paths or raw error output, because
// everyone who can read the API's files can read it.
public sealed record BackupStatus
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public required DateTimeOffset UpdatedAt { get; init; }
    public required bool LocalEncrypted { get; init; }
    public required bool S3 { get; init; }
    public required IReadOnlyList<BackupStatusCopy> Copies { get; init; }
    public BackupStatusSchedule? Schedule { get; init; }
    public BackupStatusRun? LastRun { get; init; }

    // When pgBackRest last dropped waiting changes because its queue was full. Restoring to a time
    // between then and the next backup is not possible.
    public DateTimeOffset? ChangesDroppedAt { get; init; }

    // Where the next look for dropped changes starts. It only moves past a log that was read, so a
    // look that failed is made again next time instead of being skipped.
    public DateTimeOffset? DroppedCheckedUntil { get; init; }

    // When a test restore last succeeded.
    public DateTimeOffset? LastTestRestoreAt { get; init; }

    // When the latest test restore failed, until one succeeds again.
    public DateTimeOffset? TestRestoreFailedAt { get; init; }
}
