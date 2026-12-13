using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.Status;

// The last full or incremental backup the Builder tried, scheduled or started by hand.
public sealed record BackupStatusRun
{
    public required DateTimeOffset At { get; init; }
    public required BackupKind Kind { get; init; }
    public required BackupOutcome Outcome { get; init; }

    // Whether a schedule started it, which tells a cron machine's schedule apart from a manual run.
    public bool Automatic { get; init; }
}
