namespace Alexandria.Services.Monitoring.Backups;

/// <summary>
/// The status file the Builder writes after every backup and schedule change. Its format belongs
/// to the Builder's <c>BackupStatus</c>; enums travel by name.
/// </summary>
public sealed record BackupStatusReport
{
    public const int SupportedVersion = 1;

    public int Version { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public bool LocalEncrypted { get; init; }
    public bool S3 { get; init; }
    public IReadOnlyList<BackupStatusReportCopy> Copies { get; init; } = [];
    public BackupStatusReportSchedule? Schedule { get; init; }
    public BackupStatusReportRun? LastRun { get; init; }
    public DateTimeOffset? ChangesDroppedAt { get; init; }
    public DateTimeOffset? LastTestRestoreAt { get; init; }
    public DateTimeOffset? TestRestoreFailedAt { get; init; }
}
