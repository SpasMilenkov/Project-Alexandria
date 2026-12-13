namespace Alexandria.Dto.Backups;

public sealed record BackupStatusDto
{
    public required BackupHealth Health { get; init; }

    /// <summary>False when this server was not told where the Builder's report is.</summary>
    public required bool ReportConfigured { get; init; }

    /// <summary>When the Builder last reported; null when it never did.</summary>
    public DateTimeOffset? ReportedAt { get; init; }

    /// <summary>
    /// The oldest of each copy's newest backup, so every copy is at least this fresh. Null when a
    /// copy has no backup yet.
    /// </summary>
    public DateTimeOffset? LastGoodBackupAt { get; init; }

    public DateTimeOffset? NextBackupAt { get; init; }

    /// <summary>The daily time on the server's clock, as "HH:mm"; null without a schedule or for a cron line.</summary>
    public string? ScheduledTime { get; init; }

    public DateTimeOffset? LastRunAt { get; init; }

    public BackupRunOutcome? LastRunOutcome { get; init; }

    /// <summary>When a test restore last succeeded.</summary>
    public DateTimeOffset? LastTestRestoreAt { get; init; }

    /// <summary>When the latest test restore failed; null once one succeeds again.</summary>
    public DateTimeOffset? TestRestoreFailedAt { get; init; }

    public bool? LocalEncrypted { get; init; }

    /// <summary>Whether a second copy goes to an S3 bucket, which is always encrypted.</summary>
    public bool? S3Copy { get; init; }

    public required bool Archiving { get; init; }

    public DateTimeOffset? LastArchivedAt { get; init; }

    /// <summary>Set while changes fail to reach the backups: when the latest attempt failed.</summary>
    public DateTimeOffset? ArchivingFailedAt { get; init; }

    public DateTimeOffset? ChangesDroppedAt { get; init; }
}
