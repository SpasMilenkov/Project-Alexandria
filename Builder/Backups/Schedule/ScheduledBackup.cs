namespace Builder.Backups.Schedule;

// A stack's daily backup as its timer describes it.
public sealed record ScheduledBackup
{
    public required TimeOnly Time { get; init; }

    // As systemd words it, with its time zone. Null while systemd has not planned a run.
    public string? NextRun { get; init; }

    // The Builder the timer starts. Null when its unit was changed by hand and no longer reads as ours.
    public string? Starts { get; init; }

    public ScheduleTarget Target { get; init; } = ScheduleTarget.ThisBuilder;
}
