namespace Builder.Backups.Status;

// How a regular backup ended, as the server reads it from the status file. The names are part of
// that file's format, so they must not change.
public enum BackupOutcome
{
    Succeeded,
    Failed,

    // The database or the backup container was not running.
    StackStopped,

    // Only that copy failed; the other one was saved.
    FolderFailed,
    BucketFailed,
}
