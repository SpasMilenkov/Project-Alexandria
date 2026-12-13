namespace Alexandria.Services.Monitoring.Backups;

/// <summary>The newest backup in one of the stack's backup locations, the folder or the S3 bucket.</summary>
public sealed record BackupStatusReportCopy
{
    public string Repository { get; init; } = string.Empty;
    public DateTimeOffset? LastBackupAt { get; init; }
}
