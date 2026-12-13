namespace Builder.Backups.Schedule;

// Which Builder a stack's timer starts, compared with the one running now.
public enum ScheduleTarget
{
    ThisBuilder,

    // Moved or deleted, so every run fails before it can report anything.
    Missing,

    // Still there, but another copy, such as an older release kept under its own name.
    OtherBuilder,
}
