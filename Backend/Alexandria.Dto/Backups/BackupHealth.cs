namespace Alexandria.Dto.Backups;

/// <summary>
/// The one state the admin page leads with, the most urgent first when several apply.
/// </summary>
public enum BackupHealth
{
    NotSetUp = 0,
    Healthy = 1,

    /// <summary>Set up, but backups only run when someone starts them.</summary>
    NotScheduled = 2,

    /// <summary>The scheduled backup should have run by now and has not reported.</summary>
    Overdue = 3,

    LastBackupFailed = 4,

    /// <summary>Changes stopped reaching the backups, so nothing new can be restored.</summary>
    ChangesNotArchived = 5,

    /// <summary>Changes were dropped since the last backup, so some points in time cannot be restored.</summary>
    RecoveryGap = 6,

    /// <summary>The Builder's report is missing or unreadable while archiving is on.</summary>
    Unknown = 7,

    /// <summary>The latest test restore failed, so the backups may not restore.</summary>
    TestRestoreFailed = 8,
}
