namespace Builder.Restores.Services;

// How far a restore got, which decides what going back has to undo.
internal sealed class RestoreProgress
{
    public bool StoppedApps { get; set; }
    public bool Kept { get; set; }

    // From here on the data volume no longer holds the previous database.
    public bool Changed { get; set; }

    // The database sends nothing to the backups until the restore stands.
    public bool PausedArchiving { get; set; }
}
