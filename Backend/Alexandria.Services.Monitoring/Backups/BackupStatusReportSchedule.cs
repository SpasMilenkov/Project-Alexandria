namespace Alexandria.Services.Monitoring.Backups;

public sealed record BackupStatusReportSchedule
{
    public string? Time { get; init; }
    public DateTimeOffset NextRunAt { get; init; }
}
