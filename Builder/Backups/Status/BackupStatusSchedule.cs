namespace Builder.Backups.Status;

// When the next scheduled backup should run. The server calls backups overdue once this has passed
// with no newer report, since a schedule that stopped cannot report that itself.
public sealed record BackupStatusSchedule
{
    // The daily time on the machine's clock, as "HH:mm". Null for a cron line, whose time the
    // Builder cannot read.
    public string? Time { get; init; }

    public required DateTimeOffset NextRunAt { get; init; }
}
