using Alexandria.Dto.Backups;

namespace Alexandria.Services.Monitoring.Backups;

public sealed record BackupStatusReportRun
{
    public DateTimeOffset At { get; init; }
    public BackupRunOutcome Outcome { get; init; }
}
