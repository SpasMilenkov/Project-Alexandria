using Alexandria.Common.Backups;
using Alexandria.Dto.Backups;

namespace Alexandria.Services.Monitoring.Backups;

/// <summary>
/// Decides how the backups are doing. The server decides when a backup is overdue, because a
/// schedule that stopped running cannot report that itself.
/// </summary>
public static class BackupHealthRules
{
    /// <summary>
    /// A scheduled run starts up to 15 minutes late, retries three times 10 minutes apart, and a
    /// full backup of a large database takes a while on top.
    /// </summary>
    public static readonly TimeSpan OverdueAfter = TimeSpan.FromHours(6);

    public static BackupStatusDto Evaluate(BackupStatusReading reading, DatabaseArchiving archiving, DateTimeOffset now)
    {
        var report = reading.Unreadable ? null : reading.Report;
        var lastGood = report is null ? null : LastGood(report);

        return new BackupStatusDto
        {
            Health = Health(reading, archiving, lastGood, now),
            ReportConfigured = reading.Configured,
            ReportedAt = report?.UpdatedAt,
            LastGoodBackupAt = lastGood,
            NextBackupAt = report?.Schedule?.NextRunAt,
            ScheduledTime = report?.Schedule?.Time,
            LastRunAt = report?.LastRun?.At,
            LastRunOutcome = report?.LastRun?.Outcome,
            LastTestRestoreAt = report?.LastTestRestoreAt,
            TestRestoreFailedAt = report?.TestRestoreFailedAt,
            LocalEncrypted = report?.LocalEncrypted,
            S3Copy = report?.S3,
            Archiving = archiving.Enabled,
            LastArchivedAt = archiving.LastArchivedAt,
            ArchivingFailedAt = archiving.Failing ? archiving.LastFailedAt : null,
            ChangesDroppedAt = report?.ChangesDroppedAt,
        };
    }

    /// <summary>The most urgent first, so a stopped archive is never hidden behind an old backup.</summary>
    private static BackupHealth Health(BackupStatusReading reading, DatabaseArchiving archiving, DateTimeOffset? lastGood, DateTimeOffset now)
    {
        if (reading.Unreadable) return BackupHealth.Unknown;

        if (reading.Report is not { } report) return archiving.Enabled ? BackupHealth.Unknown : BackupHealth.NotSetUp;

        if (!archiving.Enabled || archiving.Failing) return BackupHealth.ChangesNotArchived;

        if (report.LastRun is { } run && run.Outcome != BackupRunOutcome.Succeeded) return BackupHealth.LastBackupFailed;

        if (report.TestRestoreFailedAt is not null) return BackupHealth.TestRestoreFailed;

        if (report.ChangesDroppedAt is { } dropped && (lastGood is null || dropped > lastGood)) return BackupHealth.RecoveryGap;

        if (report.Schedule is not { } schedule) return BackupHealth.NotScheduled;

        if (lastGood is null || now > schedule.NextRunAt + OverdueAfter) return BackupHealth.Overdue;

        return BackupHealth.Healthy;
    }

    /// <summary>The oldest of each copy's newest backup, so a bucket that stopped getting copies shows.</summary>
    private static DateTimeOffset? LastGood(BackupStatusReport report)
    {
        if (report.Copies.Count == 0 || report.Copies.Any(copy => copy.LastBackupAt is null)) return null;

        return report.Copies.Min(copy => copy.LastBackupAt);
    }
}
